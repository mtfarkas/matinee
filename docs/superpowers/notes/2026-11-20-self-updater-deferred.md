# Self-updater — deferred items

**Status:** open: 1–4, 6–9 (from Task 6), 11, 13, 14 (from Task 7), 15–17 (from Task 8). Done: 5, 10, 12 (Task 7). Task 12 adds the manual Windows checks here.

## From Task 6 (updater exe, update/swap/rollback modes)

1. **ILCompiler version pinned in the updater project.** `src/Matinee.Updater/Matinee.Updater.csproj:16`. SDK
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
3. **The updater tests have not been built on Linux locally** (no WSL or Docker on the dev machine).
   `.github/workflows/ci.yml:50`. What the user would notice: nothing. A Linux-only compile error (CA1416) or a path
   difference would turn the CI `portable` job red. Fix: the first CI run is the check. If it fails, guard the
   offending code with `[SupportedOSPlatform("windows")]`.
4. **`rollback` mode requires `--result` but never writes it.** `src/Matinee.Update/UpdaterArgs.cs:26` and
   `src/Matinee.Updater/UpdateFlow.cs:287`. The outer updater passes a temp path that stays unused; the exit code is
   the result. What the user would notice: nothing. Fix: drop `--result` from rollback's required options, or have
   `RunRollback` write a marker.
5. **Elevation is decided with `InstallFolder.IsWritable(install)`, which is false for a missing folder.**
   `src/Matinee.Updater/UpdateFlow.cs:47`. For update mode the folder always exists. What the user would notice:
   setup's fresh install into a folder that doesn't exist yet (Task 7) would always ask for admin. Fix in Task 7:
   probe the nearest existing ancestor when the folder is missing.
   **Done in Task 7** (`feat(updater): setup and uninstall modes`): `InstallFolder.IsWritable` probes the nearest
   existing ancestor of the folder and of its parent; covered by `InstallFolderTests.MissingFolderUnderAWritableOneIsWritable`
   and `SetupFlowTests.AMissingFolderUnderAWritableOneNeedsNoAdmin`.
6. **The downgrade check uses the installed file list's version, not `Matinee.exe`'s file version** (spec "Update
   mode" step 2). `src/Matinee.Updater/UpdateVerification.cs:71`. This follows the controller's ruling: the list is
   written by the same package as the exe, works cross-platform, and the folder must have a valid list to be updated
   at all. What the user would notice: nothing. Fix: none planned; the owner may confirm.
7. **If the elevated swap succeeds but its result file can't be read, a failed start can't be rolled back.**
   `src/Matinee.Updater/UpdateFlow.cs:247` (read) and `:307` (message). What the user would notice: "didn't start, and
   the previous version couldn't be put back" without the folder's path, which is `<install>.old-<version>` beside the
   install. Fix idea: fall back to looking for the newest `<name>.old-*` sibling that is a Matinee folder.
8. **Time-of-check/time-of-use gap on the package.** `src/Matinee.Updater/UpdateVerification.cs:53`
   (`PackageCheck.Verify`) and `src/Matinee.Updater/UpdateFlow.cs:209` (`Staging.Extract`). The elevated helper opens
   the user-writable zip twice, once to hash it and once to extract it. A same-user attacker could swap the file in
   between. That attacker could already replace the temp copy of the updater, so this grants nothing new, but the
   helper is meant to trust nothing. What the user would notice: nothing, unless an attacker is present. Fix idea: open
   the zip once with `FileShare.Read`, then hash and extract from that same handle.
9. **Untested branches.** The staging cleanup after a failed second rename (`src/Matinee.Updater/UpdateFlow.cs` `SwapHere` generic catch); `src/Matinee.Updater/UpdateFlow.cs:149` and `:160` (`RunRollback` refusing when not elevated,
   or when the install isn't a Matinee folder); `:137`–`:139` (`RunSwap` swallowing a failed result write); `:94`
   (the best-effort catch around `Shell.UpdateVersion`). What the user would notice: nothing today; a regression there
   would go unseen. Fix: add FakeHost tests (a non-elevated host, a mixed install folder, a result path in a missing
   directory, a Shell that throws).

## From Task 7 (setup and uninstall modes)

10. **Setup re-registers an updated install with the page's desktop-shortcut choice.**
    `src/Matinee.Updater/SetupFlow.cs:107` calls `Shell.Register(folder, version, size, desktopShortcut)` for a fresh
    install, an adopted folder and an update of the registered install alike. The update page may have no checkbox,
    so `desktopShortcut` is false there. What the user would notice: if the Windows `Register` deletes the desktop
    shortcut when the flag is false, running a newer setup over an install removes the user's desktop shortcut. Fix:
    the Windows shell integration (Task 8) only ever adds the desktop shortcut and never removes it in `Register`, or
    setup calls `UpdateVersion` for the registered-update case.
    **Done in Task 7 fix round 1** (`fix(updater): setup only ever removes Matinee's own folders, and rolls back like an
    update`): setup calls `Shell.UpdateVersion` for the registered install (`src/Matinee.Updater/SetupFlow.cs:106`);
    `Register` is only for fresh installs and adopted folders. Covered by `SetupFlowTests.RegisteredOlderInstallIsUpdatedInPlace`.
11. **Uninstall leaves its temp copy of the updater behind.** `src/Matinee.Updater/UninstallFlow.cs:107`–`:112`
    copies the updater to `%TEMP%\matinee-uninstall-<guid>\` and runs from there; nothing deletes that copy. What the
    user would notice: an exe of a few MB left in their temp folder until temp is cleaned. Fix idea: schedule its deletion
    with `MoveFileEx(MOVEFILE_DELAY_UNTIL_REBOOT)` in the Windows host, or have it start a short-lived
    `cmd /c` that deletes the folder after the updater exits.
12. **Setup's update of an existing install doesn't watch the new version start or roll back.**
    `src/Matinee.Updater/SetupFlow.cs:100`. Update mode starts the new Matinee, and puts the previous version back if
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
13. **Uninstall shows no final confirmation.** `src/Matinee.Updater/UninstallFlow.cs` ends silently after success;
    `IUpdaterUi` has no plain message dialog. What the user would notice: the Installed apps list just drops the entry,
    which is what Windows users expect, but nothing says "Matinee was uninstalled". Fix idea: add an `Info` dialog to
    `IUpdaterUi` if the owner wants one.
14. **Time-of-check/time-of-use gap in the elevated `remove-files` step.** `src/Matinee.Updater/UninstallFlow.cs:128`
    checks `ThroughLink` for each listed file, then deletes it. If the install is admin-only but one of its subfolders
    is user-writable, a same-user attacker could replace that subfolder with a junction between the check and the
    delete, and the elevated helper would delete a listed file name in the junction's target. Same class as item 8.
    What the user would notice: nothing, unless an attacker is present. Fix idea: open each folder with
    `FILE_FLAG_OPEN_REPARSE_POINT` and delete by handle (`SetFileInformationByHandle` / `FileDispositionInfo`) relative
    to the opened, verified parent, or refuse folders whose ACL lets the user write.

## From Task 8 (the Windows host)

15. **Manual checks of the Windows host, waiting on the owner.** The dialogs are modal and weren't run on the dev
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
16. **The updater's dialogs have no owner window.** `src/Matinee.Updater/Windows/TaskDialogUi.cs` (`hwndParent` is
    never set). Matinee exits before the updater shows anything, and Windows may not let a process that wasn't in the
    foreground take focus. What the user would notice: after "Update now", the progress or error dialog may open behind
    other windows, flashing in the taskbar. Fix idea: if the manual check (item 15) shows this, call
    `AllowSetForegroundWindow` for the updater's pid in the app before it exits, or `SetForegroundWindow` on
    `TDN_CREATED`.
17. **Copy the brief didn't fix, chosen in Task 8.** `src/Matinee.Updater/Windows/InstallPage.cs` and
    `src/Matinee.Updater/Windows/TaskDialogUi.cs`. The update page says `In: {folder}` (the spec's "… in C:\…") and its
    button is `Update`; the uninstall question's main text is `Uninstall Matinee?` with an `Uninstall` button and the
    spec's `Also remove your settings and sign-in?` as the checkbox; the progress dialog's Cancel is shown disabled
    (a task dialog always has a button, and the work can't stop half-way). What the user would notice: only the
    wording. Fix: the owner may change any of these strings.
