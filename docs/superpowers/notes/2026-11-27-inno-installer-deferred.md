# Inno Setup installer: deferred items

**Open:** 1–5 (Task 3, plan `docs/superpowers/plans/2026-11-27-inno-installer.md`).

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

4. **`VersionInfoVersion` needs a numeric version.** `build/installer/Matinee.iss` sets
   `VersionInfoVersion={#AppVersion}`. A prerelease version like `0.12.0-beta.1` would fail the compile (and
   `StrToVersion` in `InitializeSetup` would skip the same-or-newer check). The user would see a failed release build.
   Fix idea: pass a numeric-only define for `VersionInfoVersion` if prereleases are ever cut.

5. **Wizard image alpha is unchecked on screen.** `build/installer/wizard-small-{55,83,110}.bmp` are 32-bit BMPs
   (BITMAPV5HEADER, straight alpha; fully transparent pixels are white). If Inno ignores the alpha, the corners show
   white, which only matters on a dark wizard. Fix idea: look at the wizard in dark mode during item 1; switch to PNGs
   (Inno 6.6+ accepts `.png` for `WizardSmallImageFile`) if the corners look wrong.
