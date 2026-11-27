# Self-updater — deferred items

**Public-release triage (approved 2026-11-21, `2026-11-20-public-release-prep-deferred.md`):** fix before going public:
8, 14, 19 and 53 (their own plan and PR). All four are **done** on `fix/pre-public-updater-preview` (plan
`docs/superpowers/plans/2026-11-21-pre-public-fixes.md`); their manual Windows checks are open in
`2026-11-21-pre-public-fixes-deferred.md`. Every other open item is fine for public, with the reason given there.

**Status (2026-11-27):** the custom updater, setup and swap code is gone (Inno installer plan, `docs/superpowers/plans/2026-11-27-inno-installer.md`); items that only concerned it are marked **Removed** below, and the open list that follows is as of 2026-11-21 (so it still names them; skip the Removed ones). Items left open: 24–33, 50, 51, 54, 56–58, 71 and the ones still open that don't say Removed. File and line references into `Matinee.Updater`, `FolderSwap`, `Staging`, `SetupBundle` and `UpdaterArgs` are to deleted code (see git history before the plan's last commit). `Staging.cs` became `PackageCheck.cs` (only `PackageCheck` is left), and `InstallFolder.Inspect`/`ReadList` are gone.

**Old status:** open: 1, 4, 6, 7, 9, 11, 13, 15–18, 20–22, 24–52, 54, 56–58, 60, 69 and 71 (70 done in `f21c4d6`; 3 and 59's CI first
runs done on PR #15's CI) (55, 72 and 73 done in `b37d381`; the owner's
manual run, item 59, passed in full on 2026-11-20, and item 15 has two small checks left; build prerequisites
are 60). Done: 2, 5, 8, 10, 12, 14, 19, 23, 53 and 61–68 (each says which commit), and the parts marked done inside 28, 38 and 58.
Task 12 checked every `file:line` against the code at `156d098`, added the minors from the review ledger, and the
manual checks. The Task 6 review's complaint that this note lacked line numbers and "what the user would notice" is
done in the same pass. Items 61–70 come from the final whole-branch review (at `008c644`); their fixes moved lines in
`UpdateFlow.cs`, `UninstallFlow.cs`, `SetupFlow.cs`, `Program.cs`, `Staging.cs`, `UpdateService.cs`,
`UpdateBannerViewModel.cs`, `UpdaterLauncher.cs` and `ReleaseAssets.cs`, so line numbers in items 1–60 for those files
are as of `156d098`/`008c644`; items 61–70 cite the code after their fix.

## From Task 6 (updater exe, update/swap/rollback modes)

1. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **ILCompiler version pinned in the updater project.** `src/Matinee.Updater/Matinee.Updater.csproj:14`–`:19` (the `KnownILCompilerPack` line is `:18`). SDK
   10.0.401 picks `Microsoft.DotNet.ILCompiler` 10.0.12, which has advisory GHSA-p3jp-9v83-76w9, and NuGet audit fails
   the restore. The project raises the pack to 10.0.15 through the SDK's own `KnownILCompilerPack` item. An explicit
   `PackageReference` breaks publish ("PrivateSdkAssemblies ItemGroup is required"). What the user would notice:
   nothing. Fix: move `global.json` to an SDK that bundles a fixed ILCompiler, then delete the override.
2. **The updater's AOT publish has not been run to the end locally.** `src/Matinee.Updater/Matinee.Updater.csproj`.
   The dev machine has no C++ linker ("Platform linker not found"); the AOT compiler itself ran with 10.0.15. What the
   user would notice: if the publish is broken, the release has no updater, and neither "Update now" nor setup works.
   Fix: Task 9 (publish into the package) must confirm a full `dotnet publish -r win-x64` on a machine or runner with
   the C++ build tools.
   Task 8 (the Windows host) re-checked how far it gets: with `-p:IlcUseEnvironmentalTools=true` the AOT compiler
   runs to the end with no AOT or trim warnings and writes a 13.4 MB `Matinee.Updater.obj`; only the link step fails.
   The brief's "`Matinee.Updater.exe` is under 10 MB" is therefore unverified too.
   **Done (verified by the owner, 2026-11-20, at `008c644`'s code):** after installing VS 2022 Build Tools with the C++
   workload, `dotnet publish src/Matinee.Updater/Matinee.Updater.csproj -c Release -r win-x64` links a 3.1 MB
   `Matinee.Updater.exe`, and `build/Matinee.Build -- publish --platform win-x64` makes a zip whose
   `Matinee/matinee-files.txt` (`version=0.6.0`) lists exactly its 243 other files, with `Matinee/Matinee.exe` and
   `Matinee/Matinee.Updater.exe`. The CI package job is still the first run on a runner (item 59).
3. **The updater tests have not been built on Linux locally** (no WSL or Docker on the dev machine).
   `.github/workflows/ci.yml:50`. What the user would notice: nothing. A Linux-only compile error (CA1416) or a path
   difference would turn the CI `portable` job red. Fix: the first CI run is the check. If it fails, guard the
   offending code with `[SupportedOSPlatform("windows")]`.
   **Done:** PR #15's CI (run 44823402520, at `cdd641b`) builds and runs them on Linux: Updater 110 passed; Update 119
   passed with 0 skipped, so the Unix-only `ReadOnlyFolderIsNotWritable` and `UnreadableSubfolderIsNotMatinee` and
   the named-mutex `UpdateLock` tests ran and passed there.
4. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`rollback` mode requires `--result` but never writes it.** `src/Matinee.Update/UpdaterArgs.cs:26` (the required options) and
   `src/Matinee.Updater/UpdateFlow.cs:291`–`:293` (`RollBack` passes the temp path; `RunRollback` at `:149` never uses it). The outer updater's temp path stays unused; the exit code is
   the result. What the user would notice: nothing. Fix: drop `--result` from rollback's required options, or have
   `RunRollback` write a marker.
5. **Elevation is decided with `InstallFolder.IsWritable(install)`, which is false for a missing folder.**
   `src/Matinee.Updater/UpdateFlow.cs:47`. For update mode the folder always exists. What the user would notice:
   setup's fresh install into a folder that doesn't exist yet (Task 7) would always ask for admin. Fix in Task 7:
   probe the nearest existing ancestor when the folder is missing.
   **Done in Task 7** (`feat(updater): setup and uninstall modes`): `InstallFolder.IsWritable` probes the nearest
   existing ancestor of the folder and of its parent; covered by `InstallFolderTests.MissingFolderUnderAWritableOneIsWritable`
   and `SetupFlowTests.AMissingFolderUnderAWritableOneNeedsNoAdmin`.
6. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **The downgrade check uses the installed file list's version, not `Matinee.exe`'s file version** (spec "Update
   mode" step 2). `src/Matinee.Updater/UpdateVerification.cs:91` (`TryCheckFolder`: `list.Version >= version`). This follows the controller's ruling: the list is
   written by the same package as the exe, works cross-platform, and the folder must have a valid list to be updated
   at all. What the user would notice: nothing. Fix: none planned; the owner may confirm.
7. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **If the elevated swap succeeds but its result file can't be read, a failed start can't be rolled back.**
   `src/Matinee.Updater/UpdateFlow.cs:251` (the read in `SwapElevated`) and `:310`–`:312` (the message in `RollBack`). What the user would notice: "didn't start, and
   the previous version couldn't be put back" without the folder's path, which is `<install>.old-<version>` beside the
   install. Fix idea: fall back to looking for the newest `<name>.old-*` sibling that is a Matinee folder.
8. **DONE in `7304ee5` (plan `docs/superpowers/plans/2026-11-21-pre-public-fixes.md`).** **Time-of-check/time-of-use gap on the package.** `src/Matinee.Update/Staging.cs:10`
   (`PackageCheck.Verify`, called from `src/Matinee.Updater/UpdateVerification.cs:63`) and `src/Matinee.Updater/UpdateFlow.cs:213` (`Staging.Extract`). The elevated helper opens
   the user-writable zip twice, once to hash it and once to extract it. A same-user attacker could swap the file in
   between. That attacker could already replace the temp copy of the updater, so this grants nothing new, but the
   helper is meant to trust nothing. What the user would notice: nothing, unless an attacker is present. Fix idea: open
   the zip once with `FileShare.Read`, then hash and extract from that same handle.
9. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Untested branches.** The staging cleanup in `SwapHere`'s generic catch (`src/Matinee.Updater/UpdateFlow.cs:230`–`:235`); `RunRollback`
   refusing when not elevated (`:151`) or when the install isn't a Matinee folder (`:161`–`:166`); `RunSwap` swallowing
   a failed result write (`:137`–`:144`); the best-effort catch around `Shell.UpdateVersion` (`:92`–`:95`). What the user would notice: nothing today; a regression there
   would go unseen. Fix: add FakeHost tests (a non-elevated host, a mixed install folder, a result path in a missing
   directory, a Shell that throws).

## From Task 7 (setup and uninstall modes)

10. **Setup re-registers an updated install with the page's desktop-shortcut choice.**
    `src/Matinee.Updater/SetupFlow.cs:105`–`:107` calls `Shell.Register(folder, version, size, desktopShortcut)` for a fresh
    install, an adopted folder and an update of the registered install alike. The update page may have no checkbox,
    so `desktopShortcut` is false there. What the user would notice: if the Windows `Register` deletes the desktop
    shortcut when the flag is false, running a newer setup over an install removes the user's desktop shortcut. Fix:
    the Windows shell integration (Task 8) only ever adds the desktop shortcut and never removes it in `Register`, or
    setup calls `UpdateVersion` for the registered-update case.
    **Done in Task 7 fix round 1** (`fix(updater): setup only ever removes Matinee's own folders, and rolls back like an
    update`): setup calls `Shell.UpdateVersion` for the registered install (`src/Matinee.Updater/SetupFlow.cs:106`);
    `Register` is only for fresh installs and adopted folders. Covered by `SetupFlowTests.RegisteredOlderInstallIsUpdatedInPlace`.
11. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Uninstall leaves its temp copy of the updater behind.** `src/Matinee.Updater/UninstallFlow.cs:107`–`:114`
    (`RelaunchFromTemp`) copies the updater to `%TEMP%\matinee-uninstall-<guid>\` and runs from there; nothing deletes that copy. What the
    user would notice: an exe of a few MB left in their temp folder until temp is cleaned. Fix idea: schedule its deletion
    with `MoveFileEx(MOVEFILE_DELAY_UNTIL_REBOOT)` in the Windows host, or have it start a short-lived
    `cmd /c` that deletes the folder after the updater exits.
12. **Setup's update of an existing install doesn't watch the new version start or roll back.**
    `src/Matinee.Updater/SetupFlow.cs:125`–`:133`. Update mode starts the new Matinee, and puts the previous version back if
    it fails to start; setup ends with "Matinee is installed." and Open / Close (spec "Setup mode" step 3), and the
    `.old-*` folder is deleted right after the swap. What the user would notice: if the new build can't start, Open
    does nothing visible and the previous version is gone. Fix idea: keep the `.old-*` folder until Open's
    `StartAndWatch` reports Started, and roll back through `UpdateFlow`'s rollback when it fails.
    **Done in Task 7 fix round 1** (same commit as item 10): an update or adoption of an older folder keeps the
    `SwapResult` (the elevated one too); Open runs `UpdateFlow.RollBack` when the start fails
    (`src/Matinee.Updater/SetupFlow.cs:129`); the old folder is deleted only after Started, or on Close
    (`:132`; an elevated one is left for the next elevated swap's cleanup). Covered by
    `SetupFlowTests.AFailedStartAfterSetupUpdatesAnInstallRollsBack`, `…ElevatedSetupUpdateRollsBackElevated` and
    `OpenAfterAnUpdateStartsTheNewVersionThenDeletesTheOldOne`.
13. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Uninstall shows no final confirmation.** `src/Matinee.Updater/UninstallFlow.cs` ends silently after success;
    `IUpdaterUi` has no plain message dialog. What the user would notice: the Installed apps list just drops the entry,
    which is what Windows users expect, but nothing says "Matinee was uninstalled". Fix idea: add an `Info` dialog to
    `IUpdaterUi` if the owner wants one.
14. **DONE in `4f54638` and `40976a4` (plan `docs/superpowers/plans/2026-11-21-pre-public-fixes.md`).** **Time-of-check/time-of-use gap in the elevated `remove-files` step.** `src/Matinee.Updater/UninstallFlow.cs:128` (`:168`–`:176`, `ThroughLink`)
    checks `ThroughLink` for each listed file, then deletes it. If the install is admin-only but one of its subfolders
    is user-writable, a same-user attacker could replace that subfolder with a junction between the check and the
    delete, and the elevated helper would delete a listed file name in the junction's target. Same class as item 8.
    What the user would notice: nothing, unless an attacker is present. Fix idea: open each folder with
    `FILE_FLAG_OPEN_REPARSE_POINT` and delete by handle (`SetFileInformationByHandle` / `FileDispositionInfo`) relative
    to the opened, verified parent, or refuse folders whose ACL lets the user write.

## From Task 8 (the Windows host)

15. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Manual checks of the Windows host, waiting on the owner.** The dialogs are modal and weren't run on the dev
    machine. `src/Matinee.Updater/Windows/`. Unit tests cover the command-line quoting, the setup page's text and
    buttons, the task dialog struct sizes, the shortcut and folder-picker COM calls and `RunningFrom`; nothing below.
    What the user would notice if one is broken: a missing or wrong dialog, a stray UAC prompt, or a missing shortcut
    or entry. Check by hand, from a published `Matinee.Updater.exe` (needs the C++ build tools, item 2):
    - Run it with no arguments (no payload): a task dialog says `Run Matinee to update it.`
    - A setup exe on a clean profile: `Install Matinee {v}` / `To: …\Programs\Matinee`, the `Add a desktop shortcut`
      checkbox, `Change folder…` / `Install` / `Cancel`. Change folder… opens the folder picker at the current folder;
      a non-empty folder gives `Pick an empty folder.` and the page again; `C:\Program Files\Matinee` puts the shield
      on Install, and Install then asks UAC once.
    - Progress: the dialog only shows for work over 500 ms, its Cancel is greyed out, and it is gone before the next
      dialog or UAC prompt.
    - After install: `Matinee.lnk` in the Start menu (and on the desktop if ticked); Settings → Apps lists Matinee with
      its version, publisher, icon and size; Uninstall there runs `Matinee.Updater.exe uninstall`.
    - Setup over that install: `Update Matinee {old} to {v}`, `In: {folder}`, `Update` / `Cancel`, no Change folder… and
      no checkbox; the desktop shortcut is still there afterwards.
    - Uninstall: `Uninstall Matinee?` with the `Also remove your settings and sign-in?` checkbox; both shortcuts and
      the entry go.
    - Declining UAC in an update shows the "admin rights weren't given" error and Matinee starts again, unelevated.
    Fix: report what fails; the fix goes in the file named above.
    **Mostly done by the owner's run on 2026-11-20 (item 59):** the setup page, shield and single UAC prompt, the
    Start-menu and desktop shortcuts, the installed-apps entry and its Uninstall, the update page with no Change
    folder…, the kept desktop shortcut, uninstall with and without data, and a declined UAC all passed. Not exercised:
    running the updater with no arguments, and picking a non-empty folder in Change folder… (`Pick an empty folder.`).
16. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **The updater's dialogs have no owner window.** `src/Matinee.Updater/Windows/TaskDialogUi.cs:258` (the task
    dialog struct is built without `hwndParent`, `Native.cs:38`). Matinee exits before the updater shows anything, and Windows may not let a process that wasn't in the
    foreground take focus. What the user would notice: after "Update now", the progress or error dialog may open behind
    other windows, flashing in the taskbar. Fix idea: if the manual check (item 15) shows this, call
    `AllowSetForegroundWindow` for the updater's pid in the app before it exits, or `SetForegroundWindow` on
    `TDN_CREATED`.
17. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Copy the brief didn't fix, chosen in Task 8.** `src/Matinee.Updater/Windows/InstallPage.cs` and
    `src/Matinee.Updater/Windows/TaskDialogUi.cs`. The update page says `In: {folder}` (the spec's "… in C:\…") and its
    button is `Update`; the uninstall question's main text is `Uninstall Matinee?` with an `Uninstall` button and the
    spec's `Also remove your settings and sign-in?` as the checkbox; the progress dialog's Cancel is shown disabled
    (a task dialog always has a button, and the work can't stop half-way). What the user would notice: only the
    wording. Fix: the owner may change any of these strings.

## From Task 8 (the Windows host), continued

18. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`WaitForExit` says "still running" at once when the process handle is denied.**
    `src/Matinee.Updater/Windows/WindowsProcesses.cs:29`–`:32`. For an elevated Matinee the unelevated updater may not be
    able to wait on it; the catch returns `HasExited`, which then throws too and gives false. What the user would
    notice: "Close the other Matinee windows to finish updating." straight away, with Retry, even though the window was
    closed a moment later. Fix: poll `RunningFrom` / `HasExited` until the timeout instead of giving up on the first
    failure.
19. **DONE in `925302b` and `40976a4` (plan `docs/superpowers/plans/2026-11-21-pre-public-fixes.md`).** **`runas` through `Process.Start` lacks `SEE_MASK_NOZONECHECKS`.** `src/Matinee.Updater/Windows/WindowsElevation.cs:17`–`:23`.
    A setup exe downloaded from the internet has the Mark of the Web, and re-launching it elevated may show a
    security warning before the UAC prompt. What the user would notice: two prompts instead of one (manual check, item 59).
    Fix: call `ShellExecuteEx` with `SEE_MASK_NOZONECHECKS`.
20. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **The error dialog can't be closed with Esc or the close box.** `src/Matinee.Updater/Windows/TaskDialogUi.cs:19`
    (`Error`; the install, done and uninstall dialogs at `:44`, `:75`, `:85` do set `TDF_ALLOW_DIALOG_CANCELLATION`).
    What the user would notice: Esc does nothing on an error; only OK closes it. Fix: pass
    `Flags = TDF_ALLOW_DIALOG_CANCELLATION` there (the retry dialog at `:26` too).
21. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`FolderPicker.OpenAt` doesn't catch `UnauthorizedAccessException`.** `src/Matinee.Updater/Windows/FolderPicker.cs:74`.
    `Directory.Exists` doesn't throw it, so this is theoretical. What the user would notice: nothing today. Fix: add it to
    the filter so the picker always opens where it last was instead of failing.
22. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`TaskDialogUi.cs` holds three responsibilities, and the quick-work path is untested.**
    `src/Matinee.Updater/Windows/TaskDialogUi.cs` (310 lines: the dialogs, the progress window, the native struct);
    `src/Matinee.Updater/Windows/WindowsProcesses.cs:52`–`:73` (`StartAndWatch`). What the user would notice: nothing.
    Fix idea: split the progress window and the `TaskDialog` struct into their own files; add tests for work that ends
    before the 500 ms delay.
23. **`Register` must not delete an existing desktop shortcut** (carried from Task 7). **Done in Task 8**
    (`5a42ca2`): `src/Matinee.Updater/Windows/WindowsShell.cs:32`–`:37` only ever adds the desktop shortcut. Still
    checked by hand: item 59.

## Library: release manifest, update sources, folders, swap (`src/Matinee.Update`)

From Tasks 1–5 and 7. None changes behaviour a user can see today unless said.

24. **A duplicate package key in `release.json` is accepted; the last one wins.** `src/Matinee.Update/ReleaseManifest.cs:50`
    (`result[entry.Name] = …`). The manifest is signed, so only a mistake in `release-assets` could produce it. What the
    user would notice: nothing. Fix: `TryAdd` and throw `UpdateCheckException`.
25. **`ReleaseManifest.Parse` copies its span.** `src/Matinee.Update/ReleaseManifest.cs:23` (`json.ToArray()`). A few
    hundred bytes, once a day. Fix: take `ReadOnlyMemory<byte>`.
26. **No validation of a package's `sha256` (64 hex digits) or `size` (>= 0) when parsing.**
    `src/Matinee.Update/ReleaseManifest.cs:44`–`:50`. `PackageCheck.Verify` (`src/Matinee.Update/Staging.cs:10`) compares both
    and fails on a malformed value, and the file name is checked where it is used (`UpdateService.cs:141`,
    `UpdateSource.cs:39` and `:75`). What the user would notice: a bad manifest gives "didn't pass its check" after the
    download instead of "Couldn't check" before it. Fix: validate in `Parse`.
27. **Tests assert only the exception type.** `tests/Matinee.Update.Tests/ManifestVerifierTests.cs:39` (the tamper test
    flips a structural byte, so the parse may reject it before the signature does) and `:68` (schema 2; a missing sha256
    is the same: the type is asserted, not whether parse or signature refused it).
    `tests/Matinee.Update.Tests/UpdateSourceTests.cs:122` (`MissingFileOrNotFoundThrows` asserts `ThrowsAny<Exception>`).
    Fix: assert the message and flip a byte inside the signed text.
28. **`UpdateSources.Resolve` throws for the override `http://` with nothing after it.**
    `src/Matinee.Update/UpdateSource.cs:96` (`new Uri(value)`). What the user would notice: with a broken
    `MATINEE_UPDATE_SOURCE`, a `UriFormatException` at startup instead of "Couldn't check for updates." Fix: `Uri.TryCreate`
    and fall back to a failing source. (The missing trailing `/` is **done**: `:95` adds it. `HttpUpdateSource`'s own
    constructor still doesn't, and a base with a `?query` still gets `/` after the query.)
29. **Small things in the transfer code.** `src/Matinee.Update/UpdateSource.cs:138` and `:145` report 1.0 twice at the end;
    `:75` rejects any name containing `..` (`a..b.zip`), safe but over-strict;
    `tests/Matinee.Update.Tests/UpdateSourceTests.cs:37`, `:128`, `:152`, `:195`, `:247` create `HttpClient`s that are never
    disposed; the `FolderUpdateSource` short-file path (`UpdateSource.cs:141`) is covered only through HTTP. What the user would
    notice: nothing. Fix: as stated.
30. **The folder walk and path compare logic is duplicated, and `Build`/`Write` accept names `Read` rejects.**
    `src/Matinee.Update/InstallFolder.cs:34`–`:41` and `src/Matinee.Update/FileList.cs:51`–`:52` (enumerate, relative
    path, separator swap, comparer); `FileList.cs:48`–`:64` (`Build`/`Write` don't reject a leading or trailing space, a
    backslash, `:` or control characters, which `Read` at `:38` refuses); `FileList.cs:53` (only the exact-case
    `matinee-files.txt` is excluded). What the user would notice: a package holding such a file name would build and then
    fail its own check (a safe failure, caught by the CI package job). Fix: one shared helper; make `Build` throw.
31. **`IsUnderTemp` misses 8.3 short names; `IsEmptyOrMissing` throws for a file path.**
    `src/Matinee.Update/InstallFolder.cs:105`–`:111` (a temp path given in short form doesn't match its long form; a root
    temp path is compared as `C:` plus a separator), `:113`–`:114` (`EnumerateFileSystemEntries` on a file path throws
    `IOException`). What the user would notice: an unextracted zip run under a short-named temp path is offered
    "Update now" instead of "Extract Matinee from the zip" (the swap still refuses, because the folder isn't a Matinee
    install). Fix: expand short names (`GetLongPathName`); check `File.Exists` first.
32. **`EnumerateFiles` may walk into linked folders inside an install.** `src/Matinee.Update/InstallFolder.cs:39`,
    `src/Matinee.Update/FileList.cs:51`. A junction inside the install folder is read as part of it. What the user would
    notice: nothing; uninstall already refuses to delete through a link (`UninstallFlow.cs:128`). Fix: skip reparse points
    with `EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint }`.
33. **Test housekeeping.** `tests/Matinee.Update.Tests/InstallFolderTests.cs:11`, `StagingTests.cs:13`, `FolderSwapTests.cs:11`
    catch only `IOException` in `Dispose`; no Windows case-insensitive `Inspect` test; the root guard uses `UserName`.
    Fix: also catch `UnauthorizedAccessException`; add the test.
34. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **A fresh install's empty-folder delete isn't retried.** `src/Matinee.Update/FolderSwap.cs:33`
    (`Directory.Delete(install)` outside `MoveWithRetry`). What the user would notice: setup into an empty folder that
    Explorer has open fails once where a retry would pass. Fix: retry it like the moves.
35. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **The first move in `Swap` failing propagates a raw exception, not `SwapFailedException`.** `src/Matinee.Update/FolderSwap.cs:39`.
    The install is untouched. What the user would notice: the error dialog shows the raw message (`SwapHere` catches it
    as `Exception` at `src/Matinee.Updater/UpdateFlow.cs:230` and says "couldn't be installed", previous version in place).
    Fix: wrap it, or leave it: the caller handles both.
36. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`Rollback`'s second move failing leaves no install under the name.** `src/Matinee.Update/FolderSwap.cs:75`–`:78`. If the
    new folder has moved to `.failed` and the old one then can't move back, nothing is at the install path and the
    exception is raw. What the user would notice: Matinee missing after a failed update that also failed to roll back;
    the error says the previous version couldn't be put back and where it is (`UpdateFlow.cs:310`). Triage: the one place
    the "no half-replaced install" rule can break.
    Final review's assessment: both folders stay whole (each move is a rename of a whole folder); the old one sits at
    `.old-<v>`, which the error names, so the user can rename it back by hand; moving `.failed` back would put the
    build that just failed to start under the install name, which is worse than an empty name with a pointer to the
    working copy. Fix: longer retries for that second move (more attempts or a longer delay than the 10 × 500 ms in
    `MoveWithRetry`), since what blocks it is almost always a file still held open for a moment; not moving `.failed`
    back.
37. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`IsTransient`'s sharing/lock branch has no test.** `src/Matinee.Update/FolderSwap.cs:155`
    (`HResult & 0xFFFF is 32 or 33`); the tests at `tests/Matinee.Update.Tests/FolderSwapTests.cs:75` and `:96` throw a plain
    `IOException`. Fix: a test with an `IOException` whose `HResult` is `unchecked((int)0x80070020)`.
38. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Missing staging tests.** `tests/Matinee.Update.Tests/StagingTests.cs:96` (`ExtractRejectsAPackageWithoutTheExe` doesn't
    assert the staging folder is gone); no test for a corrupt or non-zip file (expected: "package") or a malformed list
    first line. A redundant `Path.IsPathRooted` check sits at `src/Matinee.Update/Staging.cs:93`. Fix: add the tests, drop
    the check. Raw IO errors during extraction (disk full) were **done in Task 6**: `SwapHere` treats any exception as
    "couldn't be installed" (`src/Matinee.Updater/UpdateFlow.cs:230`, commit `988d9ac`).
39. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`.new-*` / `.failed*` leftovers are recognised only by `matinee-files.txt`, and `.failed` has no separator.**
    `src/Matinee.Update/FolderSwap.cs:117`–`:118`. `Matinee.failedanything` beside `Matinee`, holding a
    `matinee-files.txt`, is deleted with the other leftovers. What the user would notice: only a folder of theirs named like
    that and holding that file would be lost. Fix: require `name + ".failed"` followed by the end or `-`, and `Matinee.exe`
    plus a readable list.
40. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **A `.old-*` folder of a Mixed install is never cleaned.** `src/Matinee.Update/FolderSwap.cs:116` (only
    `FolderKind.Matinee` is deleted). What the user would notice: disk use, a few hundred MB, until deleted by hand.
    Fix: delete an `.old-*` whose list says Matinee even if files were added.
41. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Setup deletes the old folder on Close, before the new version ever started.** `src/Matinee.Updater/SetupFlow.cs:127`–`:132`
    (Close skips `StartAndWatch`, then `:132` deletes `swap.OldFolder`). What the user would notice: if the new build
    is broken, there is no previous version to roll back to, and Close gave no chance to find out. Fix: keep the `.old-*`
    folder; the next update's `DeleteLeftovers` removes it.
42. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Setup's update path doesn't delete `<data>\updates\`.** `src/Matinee.Updater/SetupFlow.cs:132`–`:133` (update mode does,
    at `UpdateFlow.cs:86`). What the user would notice: a staged package in `%LOCALAPPDATA%\Matinee\updates` (harmless;
    the next banner download replaces it). Fix: `DeleteQuietly` after Started.

## Updater: setup, uninstall, command line

43. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`UpdaterArgs.ToArgs` doesn't validate required options, and an empty option value passes `Parse`.**
    `src/Matinee.Update/UpdaterArgs.cs:34`–`:46` and `:71`. An empty value is fragile on a command line (Task 8's quoting
    makes it `""`, which parses back, but nothing checks it). What the user would notice: nothing. Fix: `ToArgs` throws
    for a missing required option; `Parse` rejects empty values.
44. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Option names are spelled in three places.** `src/Matinee.Update/UpdaterArgs.cs:24`–`:32`, `:38`–`:44`, `:87`–`:94`. Fix:
    one table of name, getter and setter.
45. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`SetupBundle.TryRead` reads the whole manifest and signature blobs with no cap before they are verified.**
    `src/Matinee.Update/SetupBundle.cs:79`–`:86` (`int.MaxValue` is the only limit: up to about 2 GB allocated from a
    tampered exe). What the user would notice: nothing, unless someone hands them a crafted setup exe. Fix: cap both
    at 1 MB (the real ones are under 1 KB).
46. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`SetupBundle.Write` doesn't guard `output == updaterExe`, or clean up a partial output.**
    `src/Matinee.Update/SetupBundle.cs:36`–`:38` (`FileMode.Create` would truncate the updater it is about to read).
    Only `release-assets` calls it. Fix: refuse equal paths; delete the output on failure. The overflow branch
    (`:77`–`:78`, lengths that sum past the file) has no test in `tests/Matinee.Update.Tests/SetupBundleTests.cs`.
47. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Uninstall ignores whether the process it waited for exited.** `src/Matinee.Updater/UninstallFlow.cs:27`. What the user
    would notice: if the temp-copy relaunch's parent doesn't exit within 30 s, a later "Close Matinee to uninstall it." or
    a file-in-use error says nothing about the real cause. Fix: act on the result.
48. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **`Shell.Unregister` throwing skips the requested data removal.** `src/Matinee.Updater/UninstallFlow.cs:65`–`:78`. What
    the user would notice: after a registry error the entry stays and "Also remove your settings" was ignored; running
    uninstall again works. Fix: try/catch around `Unregister`, then still remove the data.
49. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Untested: the `ThroughLink` guard** (`src/Matinee.Updater/UninstallFlow.cs:128`, `:168`–`:176`), and setup with a bad
    signature or a package for another platform (`tests/Matinee.Updater.Tests/SetupFlowTests.cs:418` damages only the
    zip). Fix: a symlink test (works on Linux CI) and two more tamper cases.

## Packaging and release (`build/Matinee.Build`, `.github/workflows`)

50. **`CheckSetups` accepts a setup exe of the current version that no package produced.** `build/Matinee.Build/ReleaseAssets.cs:111`–`:119`.
    A leftover `Matinee-0.7.0-linux-x64-setup.exe` in the folder is uploaded by the `Matinee-*-setup.exe` glob
    (`.github/workflows/release-please.yml:154`) with no signature or checksum. What the user would notice: nothing today
    (one platform, a fresh runner folder). Fix: fail, or delete it, when it has no package.
51. **`ReleaseConfigTests` doesn't check the setup exe is uploaded.** `tests/Matinee.Build.Tests/ReleaseConfigTests.cs:91` (the
    list lacks `Matinee-*-setup.exe`). Fix: add it.
52. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **No check that the updater and the app are the same version.** `build/Matinee.Build/ReleaseAssets.cs:48`
    (`ExtractUpdater`). Both come from one commit, so only a hand-assembled package could differ. Fix: compare file versions.

## App: update service and banner (`src/Matinee.App`)

53. **DONE in `45b9d2e` and `40976a4` (plan `docs/superpowers/plans/2026-11-21-pre-public-fixes.md`).** **The banner overlays the top of the page instead of owning a row.** `src/Matinee.App/MainWindow.axaml:38`
    (`Grid.Row="1"`, `VerticalAlignment="Top"`). What the user would notice: it can cover the top of a page (a title or a
    search box) until "Later". The owner has seen it (`artifacts/banner-preview/1..6`). Fix: an `Auto` row above the content.
54. **The banner also shows on the login screen.** `src/Matinee.App/Navigation/RootViewModel.cs:72`
    (`Update is { IsVisible: true } && Player is null`). A check runs before sign-in. What the user would notice: "Matinee
    0.7.0 is available." above the sign-in form; harmless, arguably useful. Fix: also require the shell to be current.
55. **The launcher refusal reuses the download-failed text.** `src/Matinee.App/Updates/UpdateBannerViewModel.cs:146`
    ("Couldn't download the update." when `HandOff` returns false: another update running, or the updater not
    starting). Needs copy from the owner, e.g. "Couldn't start the update." Fix: a distinct `Fail` text. Since item 61,
    a download refused because an updater already holds the lock (`UpdateCheckException("busy")`) shows the same text.
    **Done in `b37d381`** (with item 73): a launcher that can't start says "Couldn't start the update."; the busy case
    has its own text.
56. **A throwing `Settings.FlushAsync` skips the exit.** `src/Matinee.App/AppServices.cs:101`. The updater is already waiting
    for Matinee to exit (30 s); Matinee stays open and the user sees nothing, then the updater shows "Close the other
    Matinee windows". Triage in the final review. Fix: `try { await FlushAsync } finally { post Exit }`.
    Final review: `SettingsStore.FlushAsync` (`src/Matinee.Core/Settings/SettingsStore.cs:34`–`:38`) can't throw: it
    only waits on and releases a semaphore, and `AppServices` passes `CancellationToken.None`. The case is effectively
    unreachable; the fix only guards against a future `FlushAsync` that does more.
57. **Banner details.** `Later` is offered in Failed (`UpdateBannerViewModel.cs:67`); Cancel while waiting for the player to
    close goes back to Available (`:127`–`:133`); a stale `Progress` callback after Retry is guarded by `State` (`:161`) but
    not by the download; no test for `ShowsUpdateBanner` (`RootViewModel.cs:72`) or the `Root.PlayerClosed` wiring
    (`src/Matinee.App/AppServices.cs:85`); a fixed 300 ms delay in
    `tests/Matinee.App.Tests/UpdateBannerViewModelTests.cs:284`. Fix: a test through `RootViewModel`; poll instead of waiting.
58. **Service lifetime and cleanup.** `src/Matinee.App/Updates/UpdateService.cs:175` (each flight's CTS is never disposed);
    `:71`–`:78` (`Dispose` doesn't cancel a running check, and `Start` after `Dispose` creates the timer again, `:67`);
    `:128` (only the first caller's `IProgress` is reported to; the banner is the only caller);
    `:144` (staged folders of other versions, or stages never handed off, are never cleaned);
    `src/Matinee.App/Updates/UpdaterLauncher.cs:42`–`:61` (the `Matinee-updater-<guid>` temp folder is never deleted after the
    updater exits, although the comment at `:53` says it goes with it). What the user would notice: a few MB of updater
    copy per update in temp, and staged packages in `<data>\updates`. Fix: sweep `<data>\updates` and
    `%TEMP%\Matinee-updater-*` at startup; dispose the CTS in `Join`'s `finally`. Tests that wait in real time:
    `tests/Matinee.App.Tests/UpdateServiceTests.cs:150`, `:303`, `:316`. The `Offered` de-duplication and the hop to the UI
    thread are **done in Task 11** (`156d098`: `UpdateBannerViewModel.cs:69`, `:74`).

## From the final whole-branch review (at `008c644`)

61. **The "one update at a time" lock died with the app.** It was a named mutex held only by the app
    (`src/Matinee.App/Updates/UpdaterLauncher.cs:39`, `:53`–`:62` at `008c644`), and the app exits right after the
    hand-off. What the user would notice: a second window's "Update now" could start a second updater, re-download
    `<data>\updates\<v>` under the first one, and both would use `<install>.new-<v>`. **Done in `7b22053`**
    (`fix(updater): the updater holds the one-update lock for its whole run`): the name moved to
    `src/Matinee.Update/UpdateLock.cs`; update mode takes the lock on its main thread at start and holds it to the end,
    the elevated helper's run included (`src/Matinee.Updater/UpdateFlow.cs:33`), and exits 2 with no dialog and no
    relaunch when another holder has it; `UpdateService.DownloadAsync` and `HandOff` refuse while the lock is held
    (`src/Matinee.App/Updates/UpdateService.cs:158`, `:191`; the banner shows Failed). The app's own check in
    `UpdaterLauncher` stays. Tests: `UpdateLockTests`, `UpdateFlowTests.ASecondUpdateWhileTheLockIsHeldExitsQuietly`,
    `TheLockIsHeldForTheWholeRunAndReleasedAfter`, `UpdateServiceTests.DownloadRefusesWhileAnUpdaterHoldsTheLock`,
    `HandOffRefusesWhileAnUpdaterHoldsTheLock`. The Linux and two-window checks are in item 59.
62. **Uninstall never removed `.old-*` / `.failed*` leftovers.** An elevated update keeps `<install>.old-<v>` for the next
    elevated swap to delete. What the user would notice: a whole previous copy of Matinee left in Program Files after
    uninstalling. **Done in `f9a98bb`** (`fix(updater): uninstall also removes the leftovers of earlier updates`):
    `FolderSwap.DeleteLeftovers` runs after the listed files are gone, in `UninstallFlow.Run` (writable,
    `src/Matinee.Updater/UninstallFlow.cs:52`) and in the elevated `RunRemoveFiles` (`:107`). Tests:
    `UninstallFlowTests.UninstallRemovesLeftoversOfEarlierUpdates`, `TheElevatedHelperRemovesLeftoversOfEarlierUpdates`.
63. **"Check for updates" after "Later" showed nothing.** The banner ignored every offer once dismissed
    (`src/Matinee.App/Updates/UpdateBannerViewModel.cs:74` at `008c644`), and Settings shows nothing for an available
    update. **Done in `4c2e780`** (`fix(app): Check for updates brings back a banner hidden with Later`): Settings calls
    `UpdateService.CheckForUserAsync` (`src/Matinee.App/Updates/UpdateService.cs:108`), which offers a found update
    again with `Manual: true`; a manual offer brings a hidden banner back and leaves a visible one as it is
    (`UpdateBannerViewModel.cs:78`). Tests: `UpdateBannerViewModelTests.CheckForUpdatesAfterLaterBringsTheBannerBack`,
    `CheckForUpdatesWhileTheBannerIsShownChangesNothing`, `SettingsViewModelTests.AboutCheckSaysNothingExtraWhenAnUpdateIsAvailable`.
64. **Staging deleted any existing `<install>.new-<v>`.** `src/Matinee.Update/Staging.cs:43`–`:48` at `008c644` deleted it
    recursively without checking it was Matinee's. What the user would notice: a folder of theirs with that name lost.
    **Done in `e447b22`**: only a folder holding `matinee-files.txt` is deleted; anything else is stepped around with
    the `-2`, `-3` name (`Staging.cs:45`). Test: `StagingTests.ExtractStagesBesideAFolderOfTheSameNameThatIsNotMatinees`.
65. **Staging checked only `Matinee.exe` and the list's version.** `src/Matinee.Update/Staging.cs:60`–`:62` at `008c644`.
    What the user would notice: a package whose list names a file it doesn't carry (or carries an unlisted file) was
    swapped in, and the next update or uninstall then treats the folder as not Matinee's. **Done in `e447b22`**: every
    listed file must exist and `InstallFolder.Inspect(staging)` must be `Matinee`, else "package" and the staging folder
    is deleted (`Staging.cs:58`–`:59`). Tests: `ExtractRejectsAPackageMissingAFileOnItsList`,
    `ExtractRejectsAPackageWithAFileNotOnItsList`.
66. **An unexpected exception in update mode didn't start Matinee again.** `src/Matinee.Updater/Program.cs:49`–`:61` at
    `008c644`. What the user would notice: Matinee closed for the update and stayed closed after the error. **Done in
    `e447b22`**: in update mode only (never in the elevated helper steps) the catch calls `UpdateFlow.RelaunchIfThere`
    (`Program.cs:64`). Tests: `ProgramTests.AnExceptionInUpdateModeStartsMatineeAgain`,
    `AnExceptionInAnElevatedStepStartsNothing`.
67. **A Windows package without the updater silently got no setup exe.** `build/Matinee.Build/ReleaseAssets.cs:49` at
    `008c644`; the upload glob `Matinee-*-setup.exe` (`.github/workflows/release-please.yml:154`) then failed. **Done in
    `e447b22`**: `release-assets` throws `BuildFailure` for a `win-*` package without `Matinee/Matinee.Updater.exe`
    (`ReleaseAssets.cs:53`); other platforms get no setup exe, as before. Tests:
    `ReleaseAssetsTests.AWindowsPackageWithoutTheUpdaterFailsAndWritesNothing`,
    `ANonWindowsPackageWithoutTheUpdaterGetsNoSetupExe`.
68. **Setup's update page said "Pick an empty folder." for a registered install that shares its folder.**
    `src/Matinee.Updater/SetupFlow.cs:91`–`:95` at `008c644`. **Done in `e447b22`**: "Matinee {v} is installed in
    {folder}, but that folder also holds other files. Move Matinee into a folder of its own to update it.", exit 1
    (`SetupFlow.cs:95`). Test: `SetupFlowTests.ARegisteredInstallSharingItsFolderIsNotUpdated`.
69. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Authenticode signing will break setup.** `src/Matinee.Update/SetupBundle.cs:58`–`:68`: `TryRead` expects the
    payload trailer to be the exe's last bytes, but signing appends a certificate table after it. What the user would
    notice: nothing today (releases aren't signed); once they are, a signed setup exe says it carries no payload
    ("run Matinee" instead of installing). Fix: locate the trailer before the PE security directory (read its offset
    and size from the optional header and look just before it), or move the payload into a resource that is signed
    with the exe.
70. **Setup doesn't take the update lock.** `src/Matinee.Updater/SetupFlow.cs:124` (`PutInPlace`) swaps the folder
    without `UpdateLock`. What the user would notice: only if the downloaded setup is run on an install during the
    seconds the banner's updater is updating the same folder to the same version. Rare, but the worst case is a broken
    install: both stage into `<install>.new-<v>`, setup's `Staging.TryDeleteStale` deletes the updater's staging folder
    (it holds `matinee-files.txt`), the updater can swap in an incomplete folder, and if `Matinee.exe` survives the
    5 s start watch, `DeleteLeftovers` then removes `.old-<v>` (final fix-wave re-review). Fix: `UpdateLock.TryTake(target)`
    in `SetupFlow.Run` before `WaitForMatinee`/`PutInPlace`, held on the main thread to the end of `Run`, refusing with
    "An update of Matinee is already running." when it is taken; plus a test.
    **Done in `f21c4d6`:** `SetupFlow.Run` takes `UpdateLock.TryTake(target)` right after the folder is chosen, before
    the adoption check, the wait for Matinee and `PutInPlace`, and holds it on its thread to the end of `Run` (so a
    banner update can't start under setup either). Taken → "Matinee in {folder} is already being updated. Run setup
    again when it has finished.", exit 2, nothing changed. Tests `SetupFlowTests.SetupStaysOutWhileAnUpdateOfTheFolderRuns`
    and `SetupHoldsTheLockWhileItUpdatesAndReleasesItAfter`; both fail without the fix.
71. **Two lock tests are weaker than they look.** `src/Matinee.Update/UpdateLock.cs:44`–`:48`: the abandoned-mutex path
    of `TryTake` (a holder that ended without releasing counts as taken) has no test, including on Linux where CI is the
    first run. And `UpdateFlowTests.TheLockIsHeldForTheWholeRunAndReleasedAfter` runs `RunSwap` on the outer updater's
    thread, where a mutex is recursive, so it wouldn't notice if the elevated helper ever started taking the lock. What
    the user would notice: nothing today; a later regression could go unseen. Fix: a test where a thread takes the lock
    and ends without disposing, then `TryTake` on another thread is non-null; run the helper on a separate thread in the
    second test.

## From the owner's manual run (2026-11-20)

72. **"Close the other Matinee windows" comes up 30–60 s late.** `src/Matinee.Updater/UpdateFlow.cs:191`–`:204`
    (`WaitForMatinee`): after the launching Matinee exits, the updater also waits (up to the rest of the 30 s budget) for
    every *other* Matinee running from the folder before it asks, and nothing is on screen meanwhile. What the user
    noticed (checks 9 and 12): after Update now, nothing for most of a minute, then the prompt. Fix idea: wait the 30 s
    only for the launching pid; if other Matinee processes are still running then, ask at once; on Retry, wait a few
    seconds for them before asking again. Possibly also show the progress window ("Waiting for Matinee to close…")
    while waiting.
    **Done in `b37d381`:** `WaitForMatinee` waits up to 30 s only for the window that handed over, asks at once about
    any other, and gives them `RetryWait` (5 s) after Retry; setup's wait benefits too. Test
    `UpdateFlowTests.AsksAboutOtherWindowsAtOnceAndWaitsBrieflyAfterRetry`. Not done: no "waiting" window during the
    first 30 s (only reached if the handing-over Matinee is slow to close). Owner re-check: checks 9 and 12.
    **Follow-up in `5033506`:** on the owner's re-run of check 11, `b37d381` asked "Close the other Matinee windows"
    with none open — a Matinee that has just exited can still be listed. `WindowsProcesses.RunningFrom` now skips
    exited processes, and other windows get up to `RetryWait` (5 s) before the first question as well as after each
    Retry. The same re-run confirmed the rollback (check 11) works: the previous version came back and the message
    said so; it now shows the message *before* starting the previous version (`UpdateFlow.RollBack`), not after the
    5 s start watch.
73. **A second window's Update now says "Couldn't download the update." while an update is already running.**
    `src/Matinee.App/Updates/UpdateBannerViewModel.cs` (the Failed text) for `UpdateCheckException("busy")` from
    `UpdateService.StageAsync` and a `HandOff` refusal (item 55 notes they share the download-failure text). What the
    user noticed (check 9): a misleading error in the other window; closing it let the running update finish, which is
    correct. Fix idea: own copy for the busy case, e.g. "Matinee is already being updated." with Later only.
    **Done in `b37d381`:** "Matinee is already being updated." in the Blocked state (Later only), for both the
    refused download and a refused hand-off while the lock is held (`UpdateService.IsUpdating`). Test
    `UpdateBannerViewModelTests.AnUpdateAlreadyRunningSaysSoWithOnlyLater`.

## Manual checks, waiting on the owner

59. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Windows checks that no automated test can make.** The dialogs, UAC, the registry, shortcuts and a real NTFS rename of
    a running install weren't run on the dev machine. If one fails: report what failed; the fix goes in the file named
    in the item it relates to (15 for the host, 10–12 and 19 for setup and elevation, 16 for focus). Needs a built updater
    (item 60) and the real signing key. Item 15 holds the Windows host's own list; it stands.

    **How to run them.** Build two versions (bump `<Version>` in `src/Matinee.App/Matinee.App.csproj` locally) and run
    `dotnet run --project build/Matinee.Build -- publish` for each. Put both zips in one folder and run
    `dotnet run --project build/Matinee.Build -- release-assets` on it with `RELEASE_SIGNING_KEY` set to the real key
    (it signs, writes `release.json` and builds `Matinee-<v>-win-x64-setup.exe`). Set `MATINEE_UPDATE_SOURCE` to that
    folder and start the older version.

    Setup and uninstall
    - [ ] Setup to the default folder: the shortcut, the installed-apps entry, "Open Matinee".
    - [ ] Setup run with "Run as administrator" refuses.
    - [ ] Setup to `C:\Program Files\Matinee`: one UAC prompt, and Matinee opens unelevated (Task Manager, Details, "Elevated" column).
    - [ ] A downloaded setup exe (from the internet, so it has the Mark of the Web) shows only one prompt: is a
          SmartScreen or security warning shown before UAC? (item 19)
    - [ ] Setup over an existing install: `Update Matinee {old} to {v}`, no Change folder, and **Register keeps an existing
          desktop shortcut** (item 23).
    - [ ] Uninstall from Settings, Apps, with and without removing data; **uninstalling a Program Files install asks UAC once**.

    Update from the banner
    - [ ] Banner, Update now: restarts on the new version, and the old folder is gone.
    - [ ] The same in Program Files: shield on the button, one UAC prompt, and **the new Matinee runs unelevated afterwards**
          (Task Manager "Elevated" column).
    - [ ] UAC declined: the current version comes back.
    - [ ] **Two Matinee windows** open during an update: the updater asks to close the other (Retry / Cancel).
    - [ ] **An elevated Matinee window** open while a normal one starts an update: the mutex (`UpdaterLauncher.cs:39`) can't be
          opened or is taken; the banner says it couldn't start, and nothing is half done.
    - [ ] Run from inside the zip (Explorer): "Extract Matinee from the zip to update it."
    - [ ] A broken new version (delete `Matinee.dll` from a staged package and re-sign): rolled back to the old one, with
          the message.
    - [ ] A real NTFS rename of a folder with a running or locked exe (Task 4): the retry loop in `FolderSwap.MoveWithRetry` copes.

    Windows host (item 15's list), and
    - [ ] **Dialogs and the UAC prompt come to the front** (ownerless, item 16): after Update now, the progress or error
          dialog and the consent prompt aren't left behind other windows.

    On CI, first runs
    - [ ] The two Unix-only tests `ReadOnlyFolderIsNotWritable` and `UnreadableSubfolderIsNotMatinee`
          (`tests/Matinee.Update.Tests/InstallFolderTests.cs:228`, `:210`) pass on the Linux `portable` job. The second relies on
          `Directory.EnumerateFiles(…, SearchOption.AllDirectories)` throwing for an unreadable subfolder.
    - [ ] The Windows package job produces a zip that has `Matinee/Matinee.exe`, `Matinee/Matinee.Updater.exe` and
          `Matinee/matinee-files.txt`.
    - [ ] The Linux `portable` job builds and runs `Matinee.Update.Tests` and `Matinee.Updater.Tests` (item 3).
    - [ ] The update-lock tests (`tests/Matinee.Update.Tests/UpdateLockTests.cs`, and the lock tests in
          `UpdateFlowTests.cs`) pass on the Linux `portable` job: they use a real named mutex (item 61).
    - [ ] Two Matinee windows on Windows: "Update now" in one hands off; the updater keeps running after the app has
          exited, and "Update now" in the other window (or a second `update` run) does nothing harmful: the banner says
          "Couldn't download the update." and no second updater starts (item 61).
    - [x] The published `Matinee.Updater.exe` is under 10 MB with Native AOT (item 2; the brief's bound): 3.1 MB.

    **Owner's run, 2026-11-20** (the numbered steps given in the session, against test releases 0.6.1 / 0.6.2 / a
    broken 0.6.2 signed with the real key). Passed: setup refusing elevation; fresh per-user install (shortcuts,
    installed-apps entry, no UAC, dialog in front); setup over an install (no Change folder, desktop shortcut kept,
    "already installed" on a rerun); banner after ~10 s; Later then Check for updates; no banner during playback; Update
    now (new version, unelevated, no `.old-*` left); hand-off waits for the player to close; a locked file (retries,
    "still in place", old version back, works after release); Program Files install (shield, one UAC, unelevated);
    Program Files update (one UAC, unelevated); uninstall from Program Files (one UAC, `.old-*` gone); declined UAC (old
    version back); uninstall with data removed; shared folder message; a Mark-of-the-Web setup (only SmartScreen before
    UAC). Findings: two windows and an elevated window both work but the prompt comes late (item 72) and the second
    window shows the wrong text (item 73). Not yet confirmed: the rollback of a broken update (the run picked up the
    good release — the Matinee that clicked Update now had been started before the update source was switched; re-run
    with the broken release swapped into the feed folder), and running from inside a zip (7-Zip only extracts the
    clicked exe, so a self-contained Matinee can't start that way at all; re-run from a full copy under `%TEMP%`, which
    is what Explorer's "Run" extracts). A broken 0.6.2 run by hand exits within a second with code 0xE0434352, so the
    5 s start watch does see it fail.

    **Re-run with `5033506`'s code, 2026-11-20 — all passed:** rollback of the broken 0.6.2 (check 11), two windows
    (9: the question comes within seconds; the other window says "Matinee is already being updated."), an elevated
    window (12), and running from a full copy under `%TEMP%` (17: "Extract Matinee from the zip to update it.").
    **This item is done**, apart from its CI first runs above, which PR #15's CI covers.

## Build prerequisites

60. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). **Native AOT publish needs Visual Studio's "Desktop development with C++" workload** (the MSVC linker and the Windows
    SDK). Without it `dotnet publish -r win-x64` for `src/Matinee.Updater` stops at "Platform linker not found". Also,
    `src/Matinee.Updater/Matinee.Updater.csproj:18` pins `Microsoft.DotNet.ILCompiler` to 10.0.15 through
    `KnownILCompilerPack`, because the pack SDK 10.0.401 picks (10.0.12) has advisory GHSA-p3jp-9v83-76w9 and NuGet audit
    fails the restore (item 1). Remove the pin when `global.json` moves to an SDK that ships a patched pack.
