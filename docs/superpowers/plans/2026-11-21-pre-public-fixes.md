# Pre-public fixes (updater 8, 14, 19, 53; previews 6) — design and plan

The five items the owner marked "fix before public" in the triage of 2026-11-21
(`docs/superpowers/notes/2026-11-20-public-release-prep-deferred.md`, "Updater and preview triage"). Item texts:
`2026-11-20-self-updater-deferred.md` (8, 14, 19, 53) and `2026-11-21-fixed-slot-previews-deferred.md` (6).
One branch from `main`, one PR. TDD for each fix; a fresh whole-branch review at the end.

## Design

### Updater 8: verify and extract the same bytes

Today the package zip (user-writable, in the user's data folder or setup's temp folder) is opened once to hash it
(`PackageCheck.Verify`) and again to extract it (`Staging.Extract` → `ZipFile.OpenRead`). A same-user program could
swap it in between.

Fix: open the zip **once**, with `FileShare.Read` (no write, no delete: on Windows nobody can change, replace or rename
it while we hold it, and an existing writer makes our open fail), hash it from that handle, and extract from the same
handle.

- `Matinee.Update`: `PackageCheck.OpenVerified(path, expected)` returns the open, verified `FileStream` (rewound);
  `PackageCheck.Verify(Stream, expected)` is the hashing core (the path overload, used by the app after a download,
  stays). `Staging.Extract(Stream, …)` reads the zip from the stream (`leaveOpen`); the path overload opens and calls it.
- `Matinee.Updater`: the modes that put files in place (update, swap, setup) open the package once and keep it open
  across `UpdateVerification` and `UpdateFlow.SwapHere`, which now take the stream instead of the path.

Even on Unix (no mandatory locks) the bytes extracted are the ones hashed: the zip is read through the handle, and a
swap only changes what the path points to.

### Updater 14: the elevated `remove-files` deletes by handle

Today `UninstallFlow.RemoveListed` checks `ThroughLink` for a file's folders, then deletes by path. A same-user program
that can write a subfolder of an admin-only install could swap that subfolder for a junction in between, and the
elevated helper would delete a file of that name in the junction's target.

Fix (Windows; the elevated step only runs there): keep the `ThroughLink` check as the cheap first filter, then
delete through one handle:

1. Open the install folder once (`FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT`, no `FILE_SHARE_DELETE`,
   so it can't be renamed or replaced while the files go), refuse it if it is itself a link, and take its real path
   (`GetFinalPathNameByHandle`).
2. For each file: open it with `DELETE` access and `FILE_FLAG_OPEN_REPARSE_POINT` (a link is opened as itself, never
   followed), take its real path from the handle, and delete it **through that handle**
   (`SetFileInformationByHandle`, `FileDispositionInfo`; a read-only file has its attribute cleared through the same
   handle first) only if the real path is inside the install folder's. Otherwise it is skipped, like a file behind a
   link is today.
3. Close the install folder's handle, then remove the empty folders as before.

Whatever happens to the path after the open, the file deleted is the file checked. Non-Windows keeps the path-based
delete (the tests run there; nothing runs elevated there).

A test hook (`afterCheck`, called between the link check and the delete) lets a Windows test swap a subfolder for a
junction at exactly that moment.

### Updater 19: `ShellExecuteEx` with `SEE_MASK_NOZONECHECKS`

`WindowsElevation.RunElevated` calls `ShellExecuteExW` itself (source-generated P/Invoke, like the rest of `Native`),
with `SEE_MASK_NOCLOSEPROCESS | SEE_MASK_NOASYNC | SEE_MASK_NOZONECHECKS` and the `runas` verb, waits on the process
handle and reads its exit code. `ERROR_CANCELLED` is still "UAC declined" (null). A Windows test runs the same code
path with the `open` verb on `cmd.exe /c exit 7` (no UAC), and the struct's x64 size is checked like the task
dialog's.

### Updater 53: the banner owns a row

`MainWindow.axaml`: rows `Auto,Auto,*`; the banner in row 1 (collapses to nothing when hidden, which it always is
during playback), the shell, the player and the notice in row 2. The banner now pushes the page down instead of
covering its top. Test: a headless layout test that the shell host starts below the banner when it shows.

### Previews 6: tile neighbours only on the hovered sheet

`SlotTable` takes an optional `neighbours(hovered, other)` filter for the slots on each side of a hover.
`TrickplayManifest.SameSheet(a, b)` says whether two positions are on one tile sheet. The tile path in
`AppServices.CreatePreviews` passes `(a, b) => manifest.SameSheet(slots.Middle(a), slots.Middle(b))` through
`TrickplayService`; the hidden-mpv path keeps both neighbours.

## Plan

1. Branch `fix/pre-public-updater-preview` from `origin/main`; this doc.
2. **Item 8**, TDD: `StagingTests` (extract from a verified stream gives the verified bytes even when the path is
   swapped after the check; on Windows the swap itself fails); `PackageCheck.OpenVerified`; `Staging.Extract(Stream)`;
   the updater flows open once and pass the stream. All updater tests green.
3. **Item 14**, TDD: Windows-only `UninstallFlowTests` (a subfolder swapped for a junction after the check: the file
   in the junction's target survives); `Windows/HandleDelete`; `RemoveListed` uses it on Windows.
4. **Item 19**, TDD: `NativeLayoutTests` size of `SHELLEXECUTEINFOW`; `WindowsHostTests` runs `cmd /c exit 7` through
   the shared launch code; `WindowsElevation` uses `ShellExecuteEx` with `SEE_MASK_NOZONECHECKS`.
5. **Item 53**: headless layout test, then the row.
6. **Item 6**, TDD: `TrickplayManifestTests.SameSheet`, `SlotTableTests` with the filter, the wiring.
7. Full test run; fresh whole-branch review; fix or note its findings.
8. Mark the five items done in their notes (with commits); manual Windows checks for 8, 14 and 19 into
   `docs/superpowers/notes/2026-11-21-pre-public-fixes-deferred.md`; PR.
