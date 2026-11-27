# Pre-public fixes — deferred items

Plan: `docs/superpowers/plans/2026-11-21-pre-public-fixes.md` (branch `fix/pre-public-updater-preview`).

**Status 2026-11-27:** M1–M3 and R2–R5 concerned the custom updater, which the Inno installer plan removed (marked **Removed** below); M4 (the banner) is still open. Original status: open: M1–M4 (manual checks on Windows, waiting on the owner) and R2–R5 (minors from the final
review, fine for public). R1 is done. The code fixes for updater items 8, 14, 19, 53 and previews item 6 are done;
their notes say which commit. The final whole-branch review's two Important code findings (legacy delete semantics,
Windows' own error box on a failed launch) are fixed in `40976a4`.

## Manual checks on Windows (the owner)

These need a real install, UAC and a downloaded file; the tests can't do them.

- **M1. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). Item 19, one prompt for a downloaded setup.** Download a setup exe built from this branch through a browser
  (so it has the Mark of the Web: Properties shows "This file came from another computer"). Run it and install into
  `C:\Program Files\Matinee`. Expect: the setup window, then **only** the UAC prompt when installing, no "Open File –
  Security Warning" before it. Declining UAC should still say `... wasn't installed, because admin rights weren't given.`
  Where: `src/Matinee.Updater/Windows/WindowsElevation.cs`.
- **M2. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). Item 8, an update into Program Files still works.** With that install, take an update through the banner
  (Update now, UAC yes). Expect: Matinee restarts on the new version, as before. The package is now held open from
  its check to its extraction (`src/Matinee.Update/Staging.cs`, `PackageCheck.OpenVerified`); nothing visible changes.
  Also run setup of the newer version over the Program Files install (setup's update page, UAC yes): same result.
- **M3. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). Item 14, uninstall from Program Files still removes everything.** Uninstall that install from Settings →
  Apps (UAC yes). Expect: the folder `C:\Program Files\Matinee` is gone, and the Start menu entry and shortcuts with it,
  as before. Files are now deleted through checked handles (`src/Matinee.Updater/Windows/HandleDelete.cs`); nothing
  visible changes.
- **M4. Item 53, the banner pushes the page down.** Run a build of this branch whose version is older than the latest
  release, so the banner shows (the headless test `TheBannerPushesThePageDownInsteadOfCoveringIt` checks the layout,
  but not how it looks). Expect: the page starts below the banner (the Home title or the search box is
  never covered); after "Later", the page moves back up under the title bar.

## From the final whole-branch review (fresh reviewer, at `c2be38c`)

- **R1. DONE in `40976a4`. A hard-linked listed file had its read-only attribute cleared.**
  `src/Matinee.Updater/Windows/HandleDelete.cs`, `Delete`. The real path of a hard link is the name it was opened by,
  so clearing read-only through the handle changed the attributes of a file that may also live outside the folder
  (the old path-based code did the same). Fixed: the delete now uses `FileDispositionInfoEx` with
  `IGNORE_READONLY_ATTRIBUTE`, so no attribute is changed (the old clear-then-delete stays only as the fallback for
  file systems without it).
- **R2. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). A listed name that is now a folder, or an install folder that is itself a link, gets a misleading message.**
  `src/Matinee.Updater/Windows/HandleDelete.cs:50`–`:53` and `src/Matinee.Updater/UninstallFlow.cs`, `Deleter.Open`.
  A directory opened without `FILE_FLAG_BACKUP_SEMANTICS` fails with access denied, so it is counted as "couldn't be
  removed" (`main` treated it as gone); a refused install folder (a link, a cloud-files placeholder) reports every file
  with "Close anything that uses them". What the user would notice: only if something replaced Matinee's files with
  folders, or the install folder is a link — the wrong reason in the error. Fix idea: map access denied on a directory
  to `Outside`, and give the refused folder its own text.
- **R3. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). The empty folders are still removed by path.** `src/Matinee.Updater/UninstallFlow.cs`, the folder loop after
  the files in `RemoveListed`. An ancestor swapped for a junction between the files and the folders could make the
  elevated helper remove an **empty** folder in the junction's target. What the user would notice: nothing (an empty
  folder, and only with an attacker present). Fix idea: open each folder with `FILE_FLAG_OPEN_REPARSE_POINT`, check its
  real path like the files, and delete it by handle.
- **R4. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). Test limits.** `tests/Matinee.Update.Tests/StagingTests.cs`, `ExtractFromAVerifiedPackageUsesTheVerifiedBytes`:
  on Windows the swap is refused, so only Unix runs exercise "the extracted bytes are the checked bytes" (Windows
  proves the sharing mode). `tests/Matinee.Updater.Tests/WindowsHostTests.cs`, `TheLaunchSkipsTheZoneCheck…`, only
  checks the mask constant; the zone check itself is M1. The struct size checks run only on x64. Nothing to fix; noted
  so the coverage isn't overstated.
- **R5. **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). `lpDirectory` is an empty string rather than null when the updater's path has no folder.**
  `src/Matinee.Updater/Windows/WindowsElevation.cs`, `Launch`. Harmless: the updater's own path always has one. Fix
  idea: pass null for an empty directory.

## Not run locally

- **Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`). The updater's Native AOT publish compiled with no warnings, but the local link step fails (`vswhere.exe` not on
  PATH; build-machine prerequisite, self-updater item 60). CI's release build runs the real AOT publish.
