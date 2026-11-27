# Inno Setup installer: deferred items

**Open:** 1, 2, 4, 5 (Task 3); 6–10 (Task 5). Done: 3 (Task 5). Plan `docs/superpowers/plans/2026-11-27-inno-installer.md`.

1. **Owner's manual check: run the setup.** `artifacts/Matinee-0.11.1-win-x64-setup.exe` (72.5 MB) compiled cleanly
   with Inno Setup 7 on the dev machine (no ISCC warnings), but it hasn't been run. The user would notice any
   behaviour bug in `build/installer/Matinee.iss` `[Code]`: the same-or-newer refusal, the "Pick an empty folder."
   check, the stale-file deletion, the uninstall "Also remove your settings and sign-in?" prompt, `/RELAUNCH`, and how
   the small wizard image looks (light and dark). Fix idea: install fresh (only-me and all-users), upgrade over an
   older build, uninstall, and run `/VERYSILENT /RELAUNCH` once.

2. **The setup exe is 32-bit.** Inno Setup 7 builds a 32-bit setup unless `SetupArchitecture=x64` is set
   (`build/installer/Matinee.iss`, `[Setup]`). It still installs in 64-bit mode (`ArchitecturesInstallIn64BitMode`),
   so the user notices nothing. Fix idea: add `SetupArchitecture=x64` if a 64-bit setup is ever wanted (the spec didn't
   ask for it).

3. **The app still expects `Matinee.Updater.exe`.** `build/Matinee.Build/Publish.cs` no longer ships it, but
   `src/Matinee.App/Updates/UpdaterLauncher.cs:15` still copies it from the install folder. A package built from this
   commit can't update itself through the old path. Planned: Task 5 switches the app to running the setup.
   **Done** in Task 5 (`feat(update): stage the setup exe and start it for an update`): `UpdaterLauncher.cs` is gone;
   the app starts the staged setup through `SetupLauncher`.

4. **`VersionInfoVersion` needs a numeric version.** `build/installer/Matinee.iss` sets
   `VersionInfoVersion={#AppVersion}`. A prerelease version like `0.12.0-beta.1` would fail the compile (and
   `StrToVersion` in `InitializeSetup` would skip the same-or-newer check). The user would see a failed release build.
   Fix idea: pass a numeric-only define for `VersionInfoVersion` if prereleases are ever cut.

5. **Wizard image alpha is unchecked on screen.** `build/installer/wizard-small-{55,83,110}.bmp` are 32-bit BMPs
   (BITMAPV5HEADER, straight alpha; fully transparent pixels are white). If Inno ignores the alpha, the corners show
   white, which only matters on a dark wizard. Fix idea: look at the wizard in dark mode during item 1; switch to PNGs
   (Inno 6.6+ accepts `.png` for `WizardSmallImageFile`) if the corners look wrong.

6. **The banner still exits Matinee itself after starting setup.** `src/Matinee.App/Updates/UpdateBannerViewModel.cs:174`
   calls `_flushAndExit()` right after `StartSetup(staged, SetupMode.Restart)` (line 161). The spec wants Matinee to
   stay open ("Installing Matinee x…") until setup's Restart Manager asks it to close, and to say "The update wasn't
   installed." if setup exits first. Until then the user sees Matinee vanish, then setup's progress, then the relaunch;
   a declined UAC leaves Matinee closed. Also the portable banner text is a stopgap (no Download button opening
   `UpdateSources.ReleasePage`). Planned: Task 6 rewrites the banner.

7. **The `/ALLUSERS` argument has no test.** `src/Matinee.App/Updates/UpdateService.cs:319` picks `/ALLUSERS` when
   `Kind == AllUsers`, but `UpdateServiceTests` only run a writable (per-user) install; making a folder unwritable on
   Windows needs an ACL. The user would notice an all-users update installing per-user (or failing). Fix idea: a
   `[WindowsFact]` that denies the test user write on a temp install folder with `DirectorySecurity`, or let the test
   pass the kind in.

8. **`SetupLauncher` has no test.** `src/Matinee.App/Updates/SetupLauncher.cs:27` starts a real process; no test
   starts one (never run a real setup). A bug in the mutex hand-over or the `Exited` exit code would show as a second
   window starting a second setup, or a banner that never learns setup ended. Fix idea: a `[WindowsFact]` that starts
   a harmless exe (e.g. `cmd.exe /c exit 3`) as the "setup" and checks the exit code and that `UpdateLock.IsHeld` is
   true until it exits.

9. **The signed manifest and signature aren't kept beside the setup.** The spec ("The update flow (app)", step 1) says
   to keep them; the Task 5 brief's `StagedUpdate` has only the setup, and nothing reads them now
   (`src/Matinee.App/Updates/UpdateService.cs`, `StageAsync`). The user notices nothing. Fix idea: write
   `offer.Check.ManifestBytes`/`Signature` beside the setup if a later step (e.g. verifying a staged setup from an
   earlier run without a fresh check) needs them.

10. **`StartSetup` ignores `StagedUpdate.Setup`.** `src/Matinee.App/Updates/UpdateService.cs:289` rebuilds the path
    from this run's offer instead of trusting the record, so a hand-made `StagedUpdate` with another path silently
    starts the offer's file. Deliberate (only a file this run's signed offer names is ever started), but surprising to
    a caller. Fix idea: none needed unless a caller ever builds its own `StagedUpdate`; then return null on a mismatch.
