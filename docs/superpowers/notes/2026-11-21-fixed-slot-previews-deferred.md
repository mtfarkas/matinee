# Fixed-slot previews (plan 11): deferred findings

**Public-release triage (approved 2026-11-21, `2026-11-20-public-release-prep-deferred.md`):** fix item 6 before going
public (with the updater fixes, in their own plan and PR); the other six are fine for public.

**Status 2026-11-21:** open: 1–5 and 7. Item 6 is done in `c2be38c` (plan `docs/superpowers/plans/2026-11-21-pre-public-fixes.md`). None breaks normal use. The owner's manual checks of the Release build all
passed on 2026-11-21.

From the final whole-branch review (Opus) of plan 11 on `fix/qol-followups`. The review's one Important finding
(trimming the cache on the UI thread) is fixed.

1. **A hover on a once-failed slot retries it at once.**
   - Where: `src/Matinee.Core/Trickplay/SlotTable.cs`. `SetHover` and the hover branch of `Next` accept
     `State.FailedOnce`.
   - The spec (settled call 3) says the retry happens only in the second pass after the fill, and that a hover on a
     failed slot doesn't trigger a grab.
   - What the user notices: nothing much. A slot still gets at most 2 grabs, but the retry ignores the 10 s buffer
     gate.
   - Fix: the hover queue takes only `Missing` slots. Test: after A's first failure, `SetHover(A)` with
     `canFill: false` gives `Next` null.
2. **Thumbnails loaded from disk raise no `SlotReady`.**
   - Where: `src/Matinee.App/Playback/TrickplayService.cs`, the load loop in `RunAsync`.
   - What the user notices: a pointer already resting on the bar while the saved thumbnails load shows only the time
     until it moves.
   - Fix: post one refresh, or `SlotReady` for the loaded slots, after the load.
3. **A video with an unknown length leaves an empty cache folder on every play.**
   - Where: `src/Matinee.App/AppServices.cs`, `CreatePreviews`.
   - What the user notices: nothing visible. Empty folders (0 bytes) pile up under `%LOCALAPPDATA%\Matinee\trickplay`,
     and `Trim` never removes them.
   - Fix: no store when `slots.Count == 0`. Optionally, `Trim` also removes empty folders.
4. **One unreadable thumbnail file stops the whole load.**
   - Where: `src/Matinee.App/Playback/PreviewDiskCache.cs`, `Store.Load`. The IO catch wraps the whole loop.
   - What the user notices: on a rare locked or unreadable `.jpg`, the remaining slots are grabbed again from the
     stream, which is wasted reading.
   - Fix: catch per file.
5. **A thumbnail that looks complete but won't decode is never remade.**
   - Where: `PreviewJpeg.ToImage` returns null, and `PreviewDiskCache` keeps the file.
   - What the user notices: rarely, that stretch shows only the time, on every play.
   - Fix: delete files that fail to decode, either when they're shown or the next time the cache opens.
6. **DONE in `c2be38c`.** **Server tiles: a neighbour on another sheet fetches and decodes that sheet.**
   - Where: `TrickplayService` grabs neighbours on the tile path too, and `ServerTileFrameSource` keeps one decoded
     sheet.
   - What the user notices: hovering at a sheet edge decodes sheet A, then B, then A again (about 23 MB each). It
     doesn't affect the owner's server, which has trickplay off.
   - Fix: on the tile path, grab neighbours only when they're on the hovered slot's sheet.
7. **The hidden mpv stays open after every slot is made.**
   - Where: `TrickplayService.RunAsync` keeps the source until the video closes.
   - What the user notices: about 30–60 MB of memory and an idle stream connection for the rest of the video.
   - Fix: dispose the source once nothing is missing and no failed slot is waiting for its retry.

Reviewer "declined to judge" items, accepted without a fix:
- the player and server durations can differ slightly near the end;
- a duration of 0 gets no previews;
- the cache can grow past the limit by the current video during a session (it's trimmed when the next video opens);
- one grabber, so a hover can wait behind one background grab;
- Settings trims without keeping a video (it can't be opened during playback);
- two services can briefly write to one folder;
- the README's estimate of about 100 MB of extra reading;
- the folder's last-write time is used as "last played".
