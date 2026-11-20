# Self-updater — deferred items

**Status:** open: 1–7 (from Task 6). Task 12 adds the manual Windows checks here.

## From Task 6 (updater exe, update/swap/rollback modes)

1. **ILCompiler version pinned in the updater project.** `src/Matinee.Updater/Matinee.Updater.csproj` (the
   `KnownILCompilerPack` update). SDK 10.0.401 picks `Microsoft.DotNet.ILCompiler` 10.0.12, which has advisory
   GHSA-p3jp-9v83-76w9; NuGet audit fails the restore. The project raises the pack to 10.0.15 through the SDK's own
   item (an explicit `PackageReference` breaks publish: "PrivateSdkAssemblies ItemGroup is required"). Users notice
   nothing. Fix: move `global.json` to an SDK that bundles a fixed ILCompiler, then delete the override.
2. **AOT publish of the updater not run to the end locally.** The dev machine has no C++ linker ("Platform linker not
   found"); ILC itself ran with 10.0.15. Task 9 (publish into the package) must confirm a full `dotnet publish -r
   win-x64` on a machine or runner with the C++ build tools.
3. **Updater tests not built on Linux locally** (no WSL/Docker on the dev machine). The CI `portable` job now runs
   `tests/Matinee.Updater.Tests`; its first run is the check.
4. **`rollback` mode requires `--result` but never writes it.** `src/Matinee.Update/UpdaterArgs.cs` (Modes table) and
   `src/Matinee.Updater/UpdateFlow.cs` `RollBack`. The outer updater passes a temp path that stays unused; the exit
   code is the result. Users notice nothing. Fix: drop `--result` from rollback's required options, or have
   `RunRollback` write a marker.
5. **Elevation is decided with `InstallFolder.IsWritable(install)`, which is false for a missing folder.**
   `src/Matinee.Updater/UpdateFlow.cs` `RunUpdate` (`h.IsWritable(install)`). For update mode the folder always
   exists. Setup's fresh install into a not-yet-created folder (Task 7) would always ask for admin. Fix in Task 7:
   probe the nearest existing ancestor when the folder is missing.
6. **Downgrade check uses the installed file list's version, not `Matinee.exe`'s file version** (spec "Update mode"
   step 2). `src/Matinee.Updater/UpdateVerification.cs`. Chosen by the controller's ruling: the list is written by the
   same package as the exe, works cross-platform, and the folder must have a valid list to be updated at all. Owner
   may confirm.
7. **If the elevated swap succeeds but its result file can't be read, a failed start can't be rolled back.**
   `src/Matinee.Updater/UpdateFlow.cs` `SwapElevated` / `RollBack`. The user sees "didn't start, and the previous
   version couldn't be put back" without the folder's path (it is `<install>.old-<version>` beside the install). Fix
   idea: fall back to looking for the newest `<name>.old-*` sibling that is a Matinee folder.
