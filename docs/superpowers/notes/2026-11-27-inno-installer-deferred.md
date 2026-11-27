# Inno Setup installer: deferred items

**Open:** 2, 4 (Task 3); 9, 10 (Task 5); 13 (Task 6); 27, 28 (follow-ups: SignPath signing, winget); 30, 32 (review minors); the banner-test half of 33; the UI-thread metered point of 34; 38–40; 46(a) rest and 46(c). Done: the owner's manual Windows checks 1, 5, 15, 16, 17–26, 35, 37 and 46(b), (d), (e) (2026-11-27); 29 (first release runs); 3 (Task 5), 6 (53d74a9), 7 and the install-kind half of 33 (9fb8c9e), 14 (Task 7), 41 and 43 (8dfbf7d), 11, 12 and 42 (5c06bc3), 8, 36 and 44 (64e32b5), 34 but its UI-thread point (64e32b5, review fix e27ad8e), 31 and 45 (1181f72). Plan `docs/superpowers/plans/2026-11-27-inno-installer.md`.

1. **Owner's manual check: run the setup.** `artifacts/Matinee-0.11.1-win-x64-setup.exe` (72.5 MB) compiled cleanly
   with Inno Setup 7 on the dev machine (no ISCC warnings), but it hasn't been run. The user would notice any
   behaviour bug in `build/installer/Matinee.iss` `[Code]`: the same-or-newer refusal, the "Pick an empty folder."
   check, the stale-file deletion, the uninstall "Also remove your settings and sign-in?" prompt, `/RELAUNCH`, and how
   the small wizard image looks (light and dark). Fix idea: install fresh (only-me and all-users), upgrade over an
   older build, uninstall, and run `/VERYSILENT /RELAUNCH` once.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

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
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

6. **The banner still exits Matinee itself after starting setup.** `src/Matinee.App/Updates/UpdateBannerViewModel.cs:174`
   calls `_flushAndExit()` right after `StartSetup(staged, SetupMode.Restart)` (line 161). The spec wants Matinee to
   stay open ("Installing Matinee x…") until setup's Restart Manager asks it to close, and to say "The update wasn't
   installed." if setup exits first. Until then the user sees Matinee vanish, then setup's progress, then the relaunch;
   a declined UAC leaves Matinee closed. Also the portable banner text is a stopgap (no Download button opening
   `UpdateSources.ReleasePage`). Planned: Task 6 rewrites the banner.
   **Done** in 53d74a9 (`feat(update): background download, restart to update, and install failures in the banner`):
   the banner stays open with "Installing Matinee x…" and says "The update wasn't installed." if setup ends first; a
   portable copy's Download opens the release page.

7. **The `/ALLUSERS` argument has no test.** `src/Matinee.App/Updates/UpdateService.cs:319` picks `/ALLUSERS` when
   `Kind == AllUsers`, but `UpdateServiceTests` only run a writable (per-user) install; making a folder unwritable on
   Windows needs an ACL. The user would notice an all-users update installing per-user (or failing). Fix idea: a
   `[WindowsFact]` that denies the test user write on a temp install folder with `DirectorySecurity`, or let the test
   pass the kind in.
   **Done** in 9fb8c9e: the kind comes from `IInstallRecords` (item 33), which tests fake;
   `StartSetupForAnAllUsersInstallAsksForAllUsers` checks `/ALLUSERS`.

8. **`SetupLauncher` has no test.** `src/Matinee.App/Updates/SetupLauncher.cs:27` starts a real process; no test
   starts one (never run a real setup). A bug in the mutex hand-over or the `Exited` exit code would show as a second
   window starting a second setup, or a banner that never learns setup ended. Fix idea: a `[WindowsFact]` that starts
   a harmless exe (e.g. `cmd.exe /c exit 3`) as the "setup" and checks the exit code and that `UpdateLock.IsHeld` is
   true until it exits.
   **Done** in 64e32b5: `tests/Matinee.App.Tests/SetupLauncherTests.cs` (`[WindowsFact]`s) start `cmd.exe` as the
   setup (`ping -n 3 127.0.0.1 >nul & exit 3`, and a bare `exit 3`): exit code 3 comes back, `UpdateLock.IsHeld` is
   true while it runs and false after, a second `TryStart` for the folder is refused meanwhile and goes ahead after,
   and a missing exe returns null with the lock free.

9. **The signed manifest and signature aren't kept beside the setup.** The spec ("The update flow (app)", step 1) says
   to keep them; the Task 5 brief's `StagedUpdate` has only the setup, and nothing reads them now
   (`src/Matinee.App/Updates/UpdateService.cs`, `StageAsync`). The user notices nothing. Fix idea: write
   `offer.Check.ManifestBytes`/`Signature` beside the setup if a later step (e.g. verifying a staged setup from an
   earlier run without a fresh check) needs them.

10. **`StartSetup` ignores `StagedUpdate.Setup`.** `src/Matinee.App/Updates/UpdateService.cs:289` rebuilds the path
    from this run's offer instead of trusting the record, so a hand-made `StagedUpdate` with another path silently
    starts the offer's file. Deliberate (only a file this run's signed offer names is ever started), but surprising to
    a caller. Fix idea: none needed unless a caller ever builds its own `StagedUpdate`; then return null on a mismatch.

11. **Retry after a failed install has no UAC shield.** On an all-users install, "Couldn't install Matinee {v}." offers
    **Retry**, which starts setup with `/ALLUSERS` (an admin prompt), but only **Restart to update** carries the shield
    (`ShowsShield`, `src/Matinee.App/Updates/UpdateBannerViewModel.cs:86`; the brief scoped it to Restart). The user
    gets a UAC prompt from a button that didn't warn of one. Fix idea: a `RetryShowsShield` (`_allUsers && CanRetry &&
    Failure == Install`) and a shield `Path` in `RetryButton` (`UpdateBanner.axaml`).
    **Done** in 5c06bc3: `RetryShowsShield` (`src/Matinee.App/Updates/UpdateBannerViewModel.cs:102`), notified with
    `State` and `Failure`; `RetryShield` in `RetryButton` (`src/Matinee.App/Updates/UpdateBanner.axaml:21`); `Preview`
    takes `installFailed`. Tests `RetryAfterAFailedAllUsersInstallShowsTheShield`, `RetryAfterAFailedDownloadHasNoShield`
    (view model) and `RetryAfterAFailedInstallForAllUsersShowsTheShield`, `RetryAfterAFailedDownloadForAllUsersHasNoShield`
    (view).

12. **A quiet download can't be seen or stopped, and swallows a manual check.** While the background download runs the
    banner is hidden and ignores offers (`AtWork`, `UpdateBannerViewModel.cs:89`), so Settings → About → Check for
    updates brings nothing up until the download ends (then "ready" shows). The user may see "an update is available"
    in About with no banner for a while on a slow link. Fix idea: on a manual offer during a quiet download, switch it
    to the visible `Downloading` state (join the same flight with a progress reporter).
    **Done** in 5c06bc3: a manual offer for the version downloading quietly, with the banner hidden, takes the download
    over (`TakeOverQuietDownload`, `UpdateBannerViewModel.cs:245`): Downloading, with progress and Cancel, joining the
    same flight. `UpdateService` now hands a shared download's progress to every caller (`ProgressFan`,
    `src/Matinee.App/Updates/UpdateService.cs:381`; a late joiner hears the latest figure at once). Cancel cancels the
    quiet download's own token too, so the shared download stops (from the catch, not a token registration: the
    catch can run inside `Cancel` and dispose a registration before it fires). Tests
    `CheckForUpdatesDuringAQuietDownloadShowsIt`, `CancellingAJoinedQuietDownloadStopsIt`,
    `UpdateServiceTests.ACallerThatJoinsADownloadHearsItsProgress`. Left: item 46 (c).

13. **Restart to update doesn't flush settings before starting setup.** The spec ("The update flow (app)", step 4)
    says "flush settings, then start the setup"; the banner calls `StartSetup` directly (`InstallAsync`), and the
    flush happens when setup's close request ends the app (Task 7, `CloseForSetupAsync`). The user would lose a setting
    changed in the last moments only if setup killed Matinee instead of asking. Fix idea: if Task 7's close path proves
    unreliable, pass a flush callback to the banner and await it before `StartSetup`.

14. **`AppServices.FlushAndExitAsync` is unused between Task 6 and Task 7.** `src/Matinee.App/AppServices.cs:103`; the
    build doesn't flag it. The user notices nothing. Fix idea: Task 7 renames it to public `CloseForSetupAsync` and
    calls it from setup's close request (planned); also Task 7 swaps the banner's `isMetered: () => false` for
    `MeteredConnection.IsMetered`.
    **Done** in Task 7 (`feat(update): install on close, and close cleanly when setup asks`).

15. **Avalonia answers a session end itself, maybe before Matinee's hook sees it.** Avalonia.Win32's own hidden
    top-level window gets `WM_QUERYENDSESSION` too and raises the lifetime's `ShutdownRequested`, after which the
    lifetime shuts down (closes the windows) on its own. Which window Windows / Restart Manager asks first isn't known,
    so on setup's close request the app may already be shutting down before `SessionWatcher` raises `SetupWantsClose`
    (`src/Matinee.App/App.axaml.cs:75`), and `CloseForSetupAsync`'s settings flush (`src/Matinee.App/AppServices.cs:104`)
    may not get to run. Install on close is safe either way: a `ShutdownRequested` raised while Windows is ending the
    session also counts as the session ending (`SessionWatcher.OnShutdownRequested`, `App.axaml.cs:77-81`), so neither
    path installs on close. It counts only then, not on every request: the lifetime's own `TryShutdown` (the last
    window closed) raises `ShutdownRequested` too. Avalonia's `ShutdownRequestedEventArgs.IsOSShutdown` would say which,
    but it is internal in 12.1.6, so the check is `GetSystemMetrics(SM_SHUTTINGDOWN)` instead
    (`SessionWatcher.IsSystemShuttingDown`), which Restart Manager's close for setup doesn't set. That it is already
    nonzero when Avalonia's window gets `WM_QUERYENDSESSION` comes from the documentation; nobody has seen it yet
    (item 16 (d)). The user would lose only a setting saved in the last
    instant before setup closed Matinee (see item 13). Fix idea: if item 16 shows the flush missed, flush settings
    synchronously in `ShutdownRequested` (or before `StartSetup`, item 13).
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

16. **Owner's manual checks for Task 7 (Windows).** Not run: launching Matinee or a setup was out of bounds. Check:
    (a) with the connection set to metered (Settings → Network → the connection → Metered connection), an offer shows
    "available" with Download instead of downloading quietly, and not metered it downloads quietly
    (`src/Matinee.App/Platform/Windows/MeteredConnection.cs`); (b) Restart to update: setup's close request ends Matinee
    once, cleanly, with no second setup started on exit; (c) a plain close after a quiet download starts the very
    silent setup and the next start is the new version; (d) signing out of Windows (or shutting down) with an update
    ready doesn't start setup (this proves `SM_SHUTTINGDOWN` is set in time, item 15); (e) the same with the player open (the overlay window is watched too). The user would
    notice an update installing at sign-out, a crash on close, or Matinee not closing for setup. Fix idea: whatever
    the check shows; for (b) and (d) item 15 is the first suspect.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

17. **Manual (owner): uninstall the old custom-setup install first.** Settings → Apps → Matinee → Uninstall (the old
    `Matinee.Updater.exe` one). The new setup doesn't migrate it, and two installs would share the Start menu name and
    the settings folder. Expect: the old folder and shortcuts gone, settings kept if you say so.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

18. **Manual: fresh only-me install.** Run the setup on a machine without Matinee. Expect: the license page with only
    Next (no "I accept" radio), the default folder `%LOCALAPPDATA%\Programs\Matinee`, the desktop shortcut unticked,
    the Matinee icon on the setup exe, in the wizard and in Settings → Apps, and "Launch Matinee" opening the app.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

19. **Manual: all-users install.** Pick all users, folder `C:\Program Files\Matinee`. Expect: one UAC prompt, and
    Matinee launched unelevated (Task Manager → Details → Elevated column: No).
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

20. **Manual: a non-empty foreign folder is refused.** Pick a folder with someone else's files. Expect the message
    "Pick an empty folder." and no way past the page (see item 1).
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

21. **Manual: update an only-me install from a local source.** Set `MATINEE_UPDATE_SOURCE` to a folder with
    `release.json`, its `.sig` and the setup exe of a newer version, and start an older build. Expect: a background
    download, the banner "Matinee x is ready", **Restart to update** closing Matinee, setup's progress window, Matinee
    reopening on the new version. Then repeat and close Matinee instead: setup runs with no window and the next start
    is the new version.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

22. **Manual: all-users Restart to update.** Expect: a UAC prompt; decline once ("The update wasn't installed."), then
    accept once (Matinee reopens unelevated). Closing Matinee with an update ready installs nothing.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

23. **Manual: stale files are removed.** Put a file in one version's `matinee-files.txt` that the next version drops.
    Expect it gone after the update, and nothing else in the folder touched (a file you added stays).
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

24. **Manual: uninstall.** Only-me, with and without "remove your settings and sign-in" (`%LOCALAPPDATA%\Matinee` is
    gone or kept). An all-users uninstall doesn't ask.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

25. **Manual: sign out with an update ready.** Close Matinee through a Windows sign-out with an update downloaded.
    Expect no setup to run (items 15, 16(d)).
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

26. **Manual: metered Wi-Fi.** Settings → Network → the connection → Metered connection. Expect the banner to offer
    **Download** instead of downloading quietly (item 16(a)).
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

27. **Follow-up: sign the setup and uninstaller with SignPath once the repo is public.** Fill the two signing
    steps in `.github/workflows/release-please.yml` (off until the repository variable `SIGN_RELEASES` is `true`; they
    fail on purpose if switched on before they're written), split `publish` so the zip is built from the signed folder, and
    prepare `SignedUninstallerDir` in `build/installer/Matinee.iss`. Until then SmartScreen warns on the setup.

28. **Follow-up: a winget manifest** for the setup exe, once releases are signed. Not started.

29. **The workflow isn't linted or run.** `.github/workflows/release-please.yml` (the Inno install and setup-exe
    steps) was not checked with actionlint locally (no Docker); CI's `workflows` job lints it on the PR. The user would
    notice a red release run. Fix idea: confirm the first real release (or a `workflow_dispatch` run) installs Inno
    Setup 7 and uploads the setup exe.
    **Done:** the first real release runs (v0.12.0, v0.12.1, 2026-11-27) installed Inno Setup 7.1.1, built the setup
    and uploaded it with the zip; CI's `workflows` job lints the file.

30. **Small gaps in the checks and tests (Tasks 1, 2).** `AMalformedInstallerIsRefused` has no `null` or empty-string
    rows (`tests/Matinee.Update.Tests/ManifestVerifierTests.cs:102`); `src/Matinee.Update/UpdateChecker.cs` has comment
    lines over 120 characters (lines 6, 10, 32, 46). In `build/Matinee.Build/ReleaseAssets.cs`: a non-Windows zip
    with a setup beside it gets an installer entry (untested; lines 96-100), the nested `Package` record typing for
    `Installer` is awkward (line 83), and the usage text in `Program.cs:14` needs a reflow. The user notices nothing.
    Fix idea: add the rows and a test, wrap the comments, a separate `Setup` record, reflow the usage.

31. **Setup script rough edges (Task 3).** `LoadStringsFromFile` reads the file lists as ANSI, not UTF-8
    (`build/installer/Matinee.iss:179,181`), so a non-ASCII file name wouldn't match its stale entry; empty folders are
    left after the stale-file delete (`.iss:193`); `IsSafeEntry` allows an inner `\` (`.iss:163`); and a failed ISCC
    run names `args[0]` (`/Qp`) instead of the script (`build/Matinee.Build/Processes.cs:13,23`). The user would see a
    stale non-ASCII file stay, an empty folder left behind, or a confusing build error. Fix idea: read as UTF-8
    (convert the bytes if Inno has no UTF-8 loader), remove empty parents, reject `\` too, and name the last argument.
    (Line numbers moved in 9fb8c9e: the lists are read in `FindStaleFiles`, `.iss:188,190`, the delete is
    `DeleteStaleFiles`, `.iss:216`, and `IsSafeEntry` is at `.iss:170`.)
    **Done** in 1181f72 (`build/installer/Matinee.iss`): `LoadFileList` (`:197`) reads the bytes with
    `LoadStringFromFile` and decodes them with `Utf8Decode`, whatever the code page (Inno 7's `LoadStringsFromFile`
    is documented to accept UTF-8 without a BOM too, but how it tells that from ANSI isn't said; the explicit decode
    leaves no doubt); `IsSafeEntry` (`:189`) refuses any `\`; `RemoveEmptyParents` (`:244`, called from
    `DeleteStaleFiles`, `:259`) removes the folders a deleted (or already missing) stale file leaves empty, walking up
    with `RemoveDir` only while the folder is under `{app}` and empty, never `{app}` itself; `Processes.Exec` takes a
    `what` (`build/Matinee.Build/Processes.cs:17`), which the installer command sets to the script
    (`build/Matinee.Build/Installer.cs:69`). Tests `InstallerTests.TheStaleFileStepReadsUtf8AndCleansUp`,
    `AFailedToolRunNamesWhatItWasGiven`. ISCC 7.1.1 compiles with no warnings. Not run on a machine: item 46 (d).

32. **Download and cleanup races (Task 5).** `UpdateService.CleanUp` (`src/Matinee.App/Updates/UpdateService.cs:107`)
    may race a setup that is finishing (log noise only); two Matinee processes downloading the same version share one
    `.part` file (`UpdateService.cs:264`); no test checks the handle is held during `SetupLauncher.TryStart`
    (`SetupLauncher.cs:15`); and `InstallOnClose` (`UpdateService.cs:329`) is guarded against a double call only by the
    launcher's mutex. The user might see an odd log line or, rarely, a failed download. Fix idea: open `.part` with
    `FileShare.None`, and keep a flag in `InstallOnClose`.

33. **Banner test gaps and a loose all-users test (Tasks 5, 6).** No tests for a manual offer while Downloading or
    Installing, Retry ending early, `IsUpdating` giving Blocked, or the Failed(Install) view
    (`tests/Matinee.App.Tests/UpdateBannerViewModelTests.cs`). Also `InstallFolder.KindOf`
    (`src/Matinee.Update/InstallFolder.cs:29`) decides all-users from "this user can't write the folder": an all-users
    install that is writable (UAC off, an elevated user, a loose ACL) is treated as per-user and gets
    `/CURRENTUSER`. Fix idea: add the tests; decide from the HKLM vs HKCU uninstall key `{AppId}_is1`.
    **Install-kind half done** in 9fb8c9e: `InstallFolder.KindOf` (`src/Matinee.Update/InstallFolder.cs`) matches the
    folder against the uninstall entry's `Inno Setup: App Path` (else `InstallLocation`) under HKLM (64-bit view; all
    users) and HKCU (only me), portable when neither names it (`InnoInstallRecords`); the writability probe is gone.
    The banner test gaps above are still open.

34. **Session-end and metered details (Task 7).** `MeteredConnectionTests` asserts nothing beyond "doesn't crash"
    (`tests/Matinee.App.Tests/MeteredConnectionTests.cs:9`; rename it); `WindowOpenedEvent.AddClassHandler` is never
    removed (`src/Matinee.App/App.axaml.cs:72`, harmless; add a comment); `MeteredConnection.IsMetered` runs
    synchronously on the UI thread when an offer arrives (`src/Matinee.App/AppServices.cs:82`); a cancelled session end
    doesn't clear `_osShutdown` (`src/Matinee.App/Platform/Windows/SessionSignals.cs:50,106`), and a cancelled Restart
    Manager request leaves `ClosingForSetup` true (`SessionSignals.cs:59,85`), so a later plain close wouldn't install
    on close in either case. The SM_SHUTTINGDOWN timing is item 15/16(d). Fix idea: assert a boolean comes back,
    clear both flags when the end or the request is cancelled.
    Also (final re-review): the OS-shutdown flag that `SessionWatcher.OnWindowClosing` sets on a main-window close with
    `WindowCloseReason.OSShutdown` (`SessionSignals.cs:115`) stays set if that `Closing` is cancelled (the player is
    stopped first, or something refuses the close), so a later plain close wouldn't install on close. Same fix: clear
    it when the close or the end is cancelled (or set it only once the window has actually closed).
    **Done** in 64e32b5, except the UI-thread point (`MeteredConnection.IsMetered` on the UI thread when an offer
    arrives), which stays open (not in this batch; the call is a COM query, quick in practice). In
    `src/Matinee.App/Platform/Windows/SessionSignals.cs`: a `WM_ENDSESSION` with `wParam` FALSE (`:99`) clears the
    session-end flag, the lifetime's OS-shutdown flag and `ClosingForSetup`, and resets the once-per-request guard, so
    a later request is raised again; a main-window close for the OS counts only once the window has closed
    (`OnWindowClosing` remembers it, `:129`; `OnWindowClosed`, `:132`, wired at `src/Matinee.App/App.axaml.cs:100`),
    and a cancel arriving after that close doesn't clear it (the app is going). `CloseForSetupAsync`
    (`src/Matinee.App/AppServices.cs:107`) checks the request still stands after the settings flush before it exits.
    The metered test is `AsksTheNetworkListManagerWithoutCrashingOnAnyThread` (it can't assert the machine's answer);
    the class handler has a comment (`App.axaml.cs:92`). Tests `ACancelledSessionEndForgetsTheOSShutdownRequest`,
    `ACancelledSetupCloseRequestIsForgotten`, `ACancelledWindowCloseForTheOSIsForgotten`,
    `AWindowClosedForTheOSStaysCounted`, `UpdateServiceTests.ACloseForSetupThatWasCalledOffLeavesMatineeOpen`. Left:
    item 46 (a).
    **Review fix** in e27ad8e (the review of b52b445..ba575b6 found 64e32b5 only partly fixed this): `MainWindow.OnClosing`
    cancels any close while the player is open, stops the player, then calls `Close()` itself, with reason
    `WindowClosing`; that second close overwrote the OS reason, so an OS or Restart Manager close (Avalonia's own
    window first, `SM_SHUTTINGDOWN` unset) during playback counted as plain and install on close ran. Now
    `MainWindow.DeferredCloseReason` (`src/Matinee.App/MainWindow.axaml.cs:31`, set at `:174`; an OS reason once put off
    is kept) is what the App's Closing handler passes for the close the window makes itself
    (`App.WatchMainWindow`, `src/Matinee.App/App.axaml.cs:112-114`). The pending OS close is cleared only by a called-off
    end (`WM_ENDSESSION` FALSE raises `SessionWatcher.EndCalledOff`, `SessionSignals.cs:113`, which also makes the
    put-off close the app's own via `ForgetDeferredCloseReason`) or by a later user close. The same deferral had
    defeated the `ClosingForSetup` clearing; the backstop below covers it. Backstop: `InstallOnClose` starts nothing while
    `Matinee.Setup` exists (`src/Matinee.App/Updates/UpdateService.cs:356`, injected `setupRunning`, the factory's
    `MutexExists`, `UpdateServiceFactory.cs:41`; only opened). Restart to update starts its setup through `StartSetup`,
    never `InstallOnClose`, so it isn't affected. Tests: `PlayerIntegrationTests.AnOSCloseDeferredForThePlayerIsStillAnOSClose`
    (fails without the carry-through), `AnOSCloseCalledOffWhileThePlayerStopsBecomesAPlainClose`,
    `AUserCloseDeferredForThePlayerIsAPlainClose` (a real `MainWindow` with a playing fake player; the OS close through
    Avalonia's internal `Window.CloseCore`, by reflection), `SessionSignalTests.ARefusedWindowCloseForTheOSIsForgottenAtTheNextClose`
    (replaces `ACancelledWindowCloseForTheOSIsForgotten`, which took a deferral for a refusal),
    `ACalledOffEndClearsAWindowCloseUnderWay`, `UpdateServiceTests.InstallOnCloseSkipsWhileASetupRuns`. With this,
    item 34 is **Done** but for its UI-thread point.

35. **Install on close vs. an uninstall or a setup run by hand: what was done, and what nobody has seen yet (final
    review, 9fb8c9e).** Three guards now: (1) a main-window close with `WindowCloseReason.OSShutdown` counts as the
    session ending (`SessionWatcher.OnWindowClosing`, `src/Matinee.App/Platform/Windows/SessionSignals.cs:115`, wired in
    `src/Matinee.App/App.axaml.cs:88`), for a Restart Manager close that reaches Avalonia's own window first; (2)
    `UpdateService.InstallOnClose` (`src/Matinee.App/Updates/UpdateService.cs:346`) looks at the install again right
    before starting: the uninstaller must be there and HKCU's uninstall entry must still name this folder; (3) the
    uninstaller waits for a running Matinee (`InitializeUninstall`, `build/installer/Matinee.iss:233`, on the
    `Matinee.Running` mutex the app holds, `App.axaml.cs:53`; not `AppMutex`, which would block Restart to update).
    Unconfirmed: that Avalonia 12.1.6 actually closes the main window with `OSShutdown` on that path (it may use
    `ApplicationShutdown`, which a plain close through `desktop.Shutdown()` also uses, so it isn't counted). The user
    would notice a very silent setup starting while setup or the uninstaller closes Matinee. Manual checks (owner):
    (a) with an update downloaded quietly, uninstall from Settings → Apps while Matinee is open: expect the uninstaller
    to ask for Matinee to be closed; close Matinee at that prompt (a plain close) and expect no very silent setup to
    start (no `setup.log` in `%LOCALAPPDATA%\Matinee\updates\<version>\`, item 41's fix); click OK and expect the
    uninstall to finish with nothing reinstalled. Also cancel the prompt once: closing Matinee afterwards installs the
    update as usual; (b) with a quiet download done, run a newer setup by hand while Matinee is open:
    expect setup to close Matinee once and no second, very silent setup to start (`setup.log` in
    `%LOCALAPPDATA%\Matinee\updates\<version>\` stays absent). Fix idea if (b) fails: also count
    `ApplicationShutdown` when the app didn't call `Exit` itself.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

36. **The uninstaller's wait is per session, not per install.** `Matinee.Running` (`InstallerIdentity.RunningMutex`, held at `App.axaml.cs:53`;
    `Matinee.iss` `RunningMutex`) is held by every running Matinee, a portable copy too, so a portable copy left open
    also makes the uninstaller ask; one running in another user's session isn't seen. The user would see "Close
    Matinee, then click OK" with only a zip copy open. Fix idea: name the mutex after the install folder (as
    `UpdateLock.NameFor` does) once Inno's script can hash the path the same way, or hold it only when `Kind` isn't
    portable.
    **Done** in 64e32b5: `App` holds `Matinee.Running` only when `IsInstalled` (`src/Matinee.App/App.axaml.cs:54,75`):
    `UpdateService.Kind`, or, where there is no update service (a build that isn't a release version),
    `InstallFolder.KindOf` with the real install records. No conflict found: the mutex has no other reader than the
    uninstaller, and an installed copy is exactly one whose uninstall entry names its folder. Still not seen: a copy
    in another user's session (unchanged, rare), and an installed copy whose uninstall entry no longer names its
    folder counts as portable and doesn't hold it (that uninstaller is then for some other folder).

37. **Manual check: a failed update rolls back without losing files.** Stale files are now worked out before the copy
    and deleted only at `ssPostInstall` (`build/installer/Matinee.iss`, `FindStaleFiles` / `DeleteStaleFiles`, lines
    180-220), so a copy that fails no longer leaves the old version short of the files it listed. Check (owner): during
    an update, keep one installed file open with a lock that Restart Manager can't close (e.g. a PowerShell
    `[IO.File]::Open(path, 'Open', 'Read', 'None')`), cancel or let setup fail, and see what Inno's rollback leaves.
    Inno may not restore files it had already overwritten before the failure (to be confirmed by this check); if it
    doesn't, the old version can be left with a mix of new and old files. The user would see Matinee fail to start
    after a failed update. Fix idea: if confirmed, say so in the README's update section, or have the app offer the
    setup again ("Couldn't install") so a retry completes the copy.
    **Done:** the owner ran this check on Windows and it passed (2026-11-27).

38. **A newer offer on a metered connection replaces an older ready update.** The banner keeps an older staged
    update on show while a newer one downloads quietly (`UpdateBannerViewModel.Show`, `src/Matinee.App/Updates/
    UpdateBannerViewModel.cs:113`), but on a metered connection nothing downloads quietly, so the newer offer shows
    "available" with Download and the older one's Restart to update goes until the newer is downloaded. The user loses
    a ready update in exchange for a newer one they must download. Fix idea: keep the older Ready state and add a
    second line or button for the newer download.

39. **Install on close still hashes the setup on the UI thread.** `UpdateService.InstallOnClose` calls `StartSetup`
    (`UpdateService.cs:347`), which verifies the ~70 MB setup, from `AppServices.OnExit` (`src/Matinee.App/
    AppServices.cs:115`) on the UI thread. The window is gone by then, so the user only sees the process linger a
    moment longer. Fix idea: none needed; if it matters, verify once when the download finishes and keep the handle.

40. **The install kind is read once.** `UpdateService.Kind` (`UpdateService.cs:74`) is read from the registry at
    start; an install moved from only-me to all-users while Matinee runs keeps its old kind until restart (install on
    close re-reads, item 35). The user would notice nothing in practice. Fix idea: none needed.

41. **Important, open (owner decides whether to fix before merge): the uninstaller's "close Matinee" prompt leads into
    install on close racing the uninstall.** `build/installer/Matinee.iss:233` (`InitializeUninstall`) and
    `src/Matinee.App/Updates/UpdateService.cs:334-347` (`InstallOnClose`). With a quiet download ready, the user
    uninstalls; the uninstaller asks them to close Matinee; they do, which is a plain close. The HKCU uninstall entry
    and `unins000.exe` still exist at that point, so `InstallOnClose`'s re-check (item 35, guard 2) passes and the
    `/VERYSILENT` setup starts. The user then clicks OK and the uninstall runs alongside that setup. The user would see
    Matinee reinstalled after uninstalling it, or a half-removed folder. As things stand, item 35's manual check (a)
    will trigger this. Fix idea: `InitializeUninstall` creates a mutex `Matinee.Uninstalling` before its wait loop
    (held for the uninstaller's life), and `InstallOnClose` returns false when `Mutex.TryOpenExisting` finds it.
    Backstop: `SetupMutex=` in `[Setup]`, with that name added to the uninstaller's `CheckForMutexes` loop, so an
    uninstall also waits for a running setup.
    **Done** in 8dfbf7d (`fix(update): no install on close while the uninstaller runs`): `InitializeUninstall`
    (`build/installer/Matinee.iss:241`) calls `CreateMutex(UninstallingMutex)` (`:244`) before its wait loop, so
    `Matinee.Uninstalling` exists for the whole uninstall; `UpdateService.InstallOnClose`
    (`src/Matinee.App/Updates/UpdateService.cs:349`) starts nothing while it exists (an injected `uninstalling`
    check; `UpdateServiceFactory.Uninstalling`, `src/Matinee.App/Updates/UpdateServiceFactory.cs:41`, opens it and
    counts an unopenable one as there). Test `InstallOnCloseSkipsWhileUninstalling`. Backstop: `SetupMutex=Matinee.Setup`
    (`Matinee.iss:54`) and the uninstaller's loop waits on `RunningMutex + ',' + SetupMutexName`. Matinee never
    creates `Matinee.Setup` and an upgrade never runs `InitializeUninstall`, so neither Restart to update nor install
    on close is blocked. A second setup started while one runs isn't refused outright: Inno asks "Setup is currently
    running… OK to continue, or Cancel", and a `/SUPPRESSMSGBOXES` setup takes the default answer and exits. The app
    never starts two at once (`UpdateLock`). Not yet seen on a real machine: item 35's manual check (a) covers it.
    Narrow races left: items 44, 45.

42. **Banner: an offer is dropped while the staged setup is being looked for, and the text can lag the offer.**
    `src/Matinee.App/Updates/UpdateBannerViewModel.cs:91` (`AtWork` includes `_finding`) and `:113-115`. (a) An offer
    that arrives while `FindThenShowAsync` hashes the setup is ignored. Example: the user presses Later, then "Check
    for updates" during the hash; that manual offer is dropped, and since `Interrupted` (Later) stops the find's result
    too, no banner comes back. (b) When the banner shows Available for an older version (not a kept staged state), `Show`
    points `_offer` at the newer version at once, but the old "Matinee x is available." text stays until the find
    finishes; a Download pressed in that gap downloads the newer version under the older text. The user would see a
    "Check for updates" that brings nothing back, or a brief mismatch between the text and what Download fetches. Fix
    idea: remember an offer that arrives while finding and show it when the find ends (a manual one always); update
    `Text` together with `_offer`, or keep `_offer` on the old one until the find decides.
    **Done** in 5c06bc3: (a) `Show` keeps an offer that arrives while finding (`UpdateBannerViewModel.cs:123`; the latest
    one, staying manual if a manual one came) and the find shows it once done (`:194`), through `Show` as usual, so a
    manual one after Later brings the banner back; (b) `_offer`, `_shown`, the install kind and the progress change
    together (`Take`, `:152`) only once the find decides, so until then the text, and what Download fetches, stay on the
    offer on show. A find whose result is dropped (Later, a download in the open) leaves `_shown` as it was, so the
    next check offers that version again. Tests `CheckForUpdatesWhileTheStagedSetupIsLookedForIsShownAfterwards`,
    `AnOfferThatArrivesWhileLookingIsShownAfterwards`, `WhileLookingTheTextAndDownloadStayOnTheShownOffer` (the find is
    held through the banner's `FindStaged` seam).

43. **The running-Matinee mutex name isn't tied between the app and the script by a test.** `src/Matinee.App/App.axaml.cs:13`
    (`RunningMutexName = "Matinee.Running"`) and `build/installer/Matinee.iss` (`RunningMutex = 'Matinee.Running'`).
    `InstallerTests` checks only the script's literal. If one of them is renamed, the uninstaller stops waiting for Matinee
    and nobody notices. Fix idea: move the name to `InstallerIdentity` (`src/Matinee.Update/InstallFolder.cs`), use it in
    `App`, and compare it with the script's constant in `InstallerTests`, as `TheAppKnowsTheScriptsAppGuid` does.
    **Done** in 8dfbf7d: `InstallerIdentity.RunningMutex`, `UninstallingMutex` and `SetupMutex`
    (`src/Matinee.Update/InstallFolder.cs:45,48,51`); `App` uses the first (`src/Matinee.App/App.axaml.cs:53`); the
    test `InstallerTests.TheAppKnowsTheScriptsMutexNames` compares all three with the script's `[Code]` constants and
    `SetupMutex=`.

44. **Minor: a narrow race between Matinee exiting and its on-close setup taking `Matinee.Setup`.**
    `src/Matinee.App/Updates/UpdateService.cs:349` (`InstallOnClose`), `src/Matinee.App/Updates/SetupLauncher.cs`
    (`TryStart`), and `build/installer/Matinee.iss:241` (`InitializeUninstall`'s wait on `RunningMutex` and
    `SetupMutexName`). Say the uninstaller is started while Matinee is already closing. `InstallOnClose` has passed
    its uninstalling check and started the setup, then Matinee exits and frees `Matinee.Running`, before the setup's
    `Setup.tmp` has created `Matinee.Setup`. If the user clicks OK in that gap, the uninstall runs alongside the
    setup. The item-41 path isn't affected: there the uninstalling mutex exists before Matinee closes. The user would
    see, rarely, Matinee reinstalled after an uninstall, or a half-removed folder. Fix idea: after starting an on-close
    setup, the launcher waits briefly (a second or two, capped) for `Matinee.Setup` to appear before Matinee exits.
    The app can't create that mutex itself, or setup would show its "currently running" prompt.
    **Done** in 64e32b5: `UpdateService.InstallOnClose` hands the started setup to an injected `untilSetupRuns`
    (`src/Matinee.App/Updates/UpdateService.cs:355`); the real one is `UpdateServiceFactory.WaitForSetupToTakeOver`
    (`src/Matinee.App/Updates/UpdateServiceFactory.cs:50`), which polls (25 ms) until `Matinee.Setup` exists (only
    opened, `MutexExists`, `:67`; never created), the setup has exited, or `SetupTakeOverLimit` (2 s, `:16`) has passed.
    Only on close; Restart to update needs no wait (Matinee stays open until setup's Restart Manager closes it). Tests
    `InstallOnCloseWaitsForTheSetupToTakeOver`, `TheWaitForSetupEndsOnceSetupHoldsItsMutex`,
    `TheWaitForSetupEndsWhenTheSetupHasEnded`, `TheWaitForSetupIsCapped`. A setup slower than 2 s to create its mutex
    still leaves the gap (rare; the uninstaller's prompt then has to be answered inside it).

45. **Minor (pre-existing): a setup started by hand after the uninstaller is past its wait loop isn't stopped.**
    `build/installer/Matinee.iss:241` (`InitializeUninstall` only waits at the start) and `[Setup]` (no `AppMutex`, by
    design: it would block Restart to update). If someone runs a setup while the uninstall is removing files, the two
    run together. The user would see a half-installed or half-removed folder, and only if they did this themselves.
    Fix idea: setup's `InitializeSetup` refuses while `Matinee.Uninstalling` exists (`CheckForMutexes`), and says so
    unless it is silent.
    **Done** in 1181f72: `InitializeSetup` (`build/installer/Matinee.iss:132`) checks `CheckForMutexes(UninstallingMutex)`
    first, logs, shows "Matinee is being uninstalled. Run this setup again once that has finished." unless silent, and
    returns False (setup exits non-zero). Restart to update and install on close are unaffected: only
    `InitializeUninstall` creates that mutex (it lives as long as the uninstaller), and the app never creates it or
    `Matinee.Setup` (test `InstallerTests.SetupRefusesWhileTheUninstallerRuns` checks the script and every
    `new Mutex(` in `src/`). Install on close also already starts nothing while it exists (item 41). Still possible:
    a setup started by hand in the instant between the uninstaller's start and its `CreateMutex` (it waits on
    `Matinee.Setup` from then on). Not run on a machine: item 46 (d).

46. **Batch fix residuals and manual checks (5c06bc3, 64e32b5, 1181f72, e27ad8e).** Open: (b)–(e); (a) is mitigated.
    (a) A called-off Restart Manager request now clears `ClosingForSetup` (item 34), but Matinee closes at the first
    request (`SetupWantsClose` is raised on `WM_QUERYENDSESSION`, `src/Matinee.App/Platform/Windows/SessionSignals.cs`),
    and Avalonia's own window may already have started the lifetime's shutdown. If the cancel arrives after that and
    before the exit, the exit looks like a plain close and install on close may start its very silent setup while the
    setup that asked is still running. The user would see, rarely, a second setup; that one meets the first one's
    `Matinee.Setup` and, with `/SUPPRESSMSGBOXES`, takes the default answer to "Setup is currently running" (item 41).
    `CloseForSetupAsync` already stays open when the cancel comes during its flush. Fix idea: raise the close on the
    confirmed `WM_ENDSESSION` TRUE instead of the query (the documented Restart Manager order), or have
    `InstallOnClose` also skip while `Matinee.Setup` exists.
    **Mitigated** in e27ad8e: `InstallOnClose` now skips while `Matinee.Setup` exists (item 34's review fix), so the
    second setup no longer starts while the setup that asked runs. Left: a setup started by hand that has already
    ended by the time Matinee exits (nothing to protect then), and moving the close to `WM_ENDSESSION` TRUE, not done.
    (b) Owner's manual checks: with a quiet download running on a slow source (`MATINEE_UPDATE_SOURCE`), Settings →
    About → Check for updates shows the banner downloading with progress; Cancel stops it and the banner says
    "available"; an all-users "Couldn't install" shows the shield on Retry.
    (c) A manual offer for a different version than the one downloading quietly (a release published mid-download) is
    still dropped (`TakeOverQuietDownload` joins only the same version); the quiet download then shows "ready" for the
    older one and the next check offers the newer. Fix idea: start the newer one in the open instead.
    (d) Owner's manual checks for the script: run a setup by hand while the uninstaller's "Close Matinee" prompt is up
    (expect "Matinee is being uninstalled…" and no install); an update that drops a file with a non-ASCII name in its
    own folder (e.g. `lib/é/x.dll` listed in the old `matinee-files.txt`) removes the file and the emptied folders, and
    leaves any folder you put a file in (item 23).
    (e) Minor: the `stillWanted` gate (`src/Matinee.App/AppServices.cs:110-113`) means that if Restart Manager calls off
    its request during the settings flush, Matinee stays open. For Restart to update the user then sees "The update
    wasn't installed." with Restart to update again (once the setup ends), which is right if setup gave up but would
    be wrong if setup goes on and replaces files under a running Matinee. Check on the machine with 16(d) and 22: during
    Restart to update, have another app refuse Restart Manager's request and see what setup and Matinee do. Fix idea:
    if setup goes on, close anyway once the request was seen (drop the gate for a setup this run started).
    **Owner's manual checks (b), (d) and (e) passed** on Windows (2026-11-27). (c) and the rest of (a) stay open as minors.
