# Fixed-slot seek-bar previews — design

Date: 2026-11-21. Status: approved; built on `fix/qol-followups` (plan 11,
`docs/superpowers/plans/2026-11-21-fixed-slot-previews.md`).

## Intent

The seek-bar previews made by Matinee itself (the owner's server has trickplay generation off) don't feel right. Today
a hover first shows the nearest frame made so far, then swaps to an exact frame grabbed for that spot. Even with the
recent distance limit, that stand-in-then-switch looks wrong. The owner compares it with Infuse against the same
server: Infuse "immediately shows a correct-feeling" image.

What feels correct is what Jellyfin's own trickplay tiles (and, almost certainly, Infuse) do: the video is split into
fixed stretches, each with exactly one thumbnail, and hovering anywhere in a stretch always shows that stretch's
thumbnail. Nothing is ever replaced by a "more exact" frame. Keyframes are seconds apart anyway, so a thumbnail a few
seconds off is never noticed; a picture that changes under a still pointer is.

Success: hovering anywhere on the bar shows the right stretch's thumbnail at once whenever it exists, and never swaps
it; a rewatched or resumed video has all its thumbnails at once; the disk use stays bounded and adjustable.

## Goals

1. **Fixed slots.** A video of duration D is split into slots of 10 s (the last one shorter). Slot `i` covers
   `[i × 10 s, (i+1) × 10 s)` and its thumbnail is the keyframe at or before the slot's start + 5 s (its middle),
   grabbed by the existing hidden mpv (`MpvFrameGrabber`, 320 px wide, as now).
2. **Hover shows the slot, never swaps.**
   - The pointer's slot has a thumbnail: it shows at once (no debounce).
   - It doesn't yet: the box shows only the time, and that slot is grabbed next, ahead of the background fill.
     When it arrives it shows if the pointer is still in that slot. From then on it's the only image for that slot.
   - Moving between slots changes the image only because the slot changed.
   - No "nearest frame" stand-ins from other slots, and no exact-position grabs.
   - **Neighbours next.** After the slot under the pointer, the slot on each side of it is grabbed (if missing), still
     ahead of the background fill. Dragging along the bar then usually finds the next slot already made. Only the
     newest hover counts: a new hover replaces the old one's queued slot and neighbours, and the grab already in
     flight finishes (and is kept). These grabs follow the hover rules for the buffer (settled call 1 below).
   - **The hidden mpv opens with playback.** When a video starts and any of its slots are missing, the hidden mpv
     opens the stream as soon as the player is playing, not on the first hover. The first hover then doesn't wait
     the 1–2 s it takes to open. When every slot is already on disk, it isn't opened at all.
3. **Background fill from the start of playback.** All slots are filled in the existing halving order (coarse first,
   then finer), so the bar is usable early everywhere. The fill pauses only while the video itself needs the
   network: paused when the player is stalled/buffering or has less than 10 s buffered ahead, and resumes when it's
   back above 10 s. (Today it needs 20 s spare and a read budget; both go. The exact gate is in the settled calls
   below.) A slot that fails to grab is retried once (see below).
4. **Thumbnails kept on disk.** Each slot's thumbnail is saved as a JPEG (320 px wide, quality ~75: about 12–18 KB).
   - Folder: `%LOCALAPPDATA%\Matinee\trickplay\`, one folder per video, separate from the image cache.
   - Opening a video loads its saved thumbnails first; only missing slots are grabbed.
   - Rough sizes: a 24-min episode (144 slots) is about 2 MB; a 2-hour film (720 slots) about 11 MB.
5. **Bounded disk use, adjustable.**
   - A Settings entry, "Seek-bar preview storage", next to "Seek bar previews": a choice of 50, 100, 200 (default),
     500, 1000 and 2000 MB.
   - Below 100 MB an advisory shows under it: few videos fit, so older ones' previews are made again (and read from
     the server again) when replayed.
   - When the total goes over the limit, whole videos are deleted, least recently played first. The video playing
     now is never deleted. Lowering the limit trims at once (see the settled calls below).
6. **Stale thumbnails are not reused.** A video's folder is keyed by item ID, media source ID, duration and bitrate;
   if the server's file is replaced (a different release), the key changes and the old folder is never read (it ages
   out through the limit).
7. **Server trickplay unchanged in feel.** When the server has trickplay tiles, they're already fixed slots: use the
   same slot rules with the server's interval, no disk cache (the server is the cache), no background fill beyond
   what's needed.

## Non-goals

- Exact-frame previews at the pointer's position.
- Previews for videos not being played (no pre-generation from library pages).
- Changing the preview box's look or size.
- Server-side trickplay generation (the owner keeps it off).
- Parallel grabbing (several hidden mpvs). One grabber for now; revisit, after measuring 1 vs 2 vs 3 grabbers against
  the owner's server, only if the previews still feel slow. The bottleneck is probably the server's disk, where
  parallel far-apart reads can make each slower and compete with the video's own stream.

## Anti-goals

- **A picture that changes while the pointer stays inside one slot.** That's the bug being fixed.
- **Hurting playback.** The fill must back off whenever the video's own buffer is low; a stall caused by previews is a
  failure even if the previews are perfect.
- **Unbounded disk use.** The cache never grows past the chosen limit for longer than it takes to finish writing the
  current video's slots.
- **Showing another video's thumbnails** (a key collision or a stale folder).

## Constraints

As in earlier plans: .NET 10, Avalonia 12, `TreatWarningsAsErrors` with 0 warnings, non-App projects stay
`IsAotCompatible`, each change gets a test that fails first, existing tests keep passing (or are changed where they
pinned the old stand-in behavior, named in the plan). Nothing leaves the machine except reads of the video stream the
player already reads; no token is ever written to disk (folder names must not contain the stream URL or headers).

## Approaches

- **A. Fixed slots, made by Matinee, kept on disk (picked).** Matches the trickplay/Infuse feel; instant on rewatch
  and resume; costs about 100 MB of extra reading per new episode once, and bounded disk space.
- **B. Fixed slots in memory only.** Same feel within one playback, but every play reads the ~100 MB again.
- **C. Turn on Jellyfin trickplay.** Matinee already uses its tiles, which are this design, but generating them is too
  heavy for the owner's Pi-class server.

The owner picked A, with the disk limit adjustable (200 MB default) and an advisory for too-small values.

## Decided with the owner

- Approach A.
- The disk limit is a setting, 200 MB by default, with a warning/advisory for too-small values.
- The stand-in-then-switch behavior goes.
- The hidden mpv opens when playback starts, and a hover's neighbouring slots are grabbed right after it.

## Expected timing (from the spike's numbers, not yet measured with this design)

On the owner's server, a 1080p H.264 thumbnail took about 170–300 ms. For a 24-minute episode (144 slots):
- **first 1–3 s:** the hidden mpv opens and the player builds its 10 s of buffer;
- **about 5 s:** ~15 thumbnails, spread evenly over the bar;
- **about 15 s:** ~50;
- **40–60 s:** all, if the buffer stays healthy;
- **on rewatch or resume:** all at once, from disk.

A hover on a slot not yet made shows the time for about a quarter second before its thumbnail appears. Heavier files
(4K, HEVC) stretch all of this out.

## My calls (correct me if wrong)

- 10 s slots; thumbnail from the slot's middle; 320 px JPEG at quality ~75.
- Choices 50–2000 MB; the advisory below 100 MB.
- Least-recently-played whole videos are evicted; the current video never.
- Background fill pauses below 10 s buffered ahead or while stalled.
- The cache key: item ID + media source ID + duration + bitrate.

## Settled after the builder check (my calls)

1. **Hover grabs and the buffer.** A grab for the slot under the pointer runs even when the buffer is under 10 s,
   one at a time, but not while the player is stalled or buffering. Then the box shows only the time, and the slot is
   grabbed once playback recovers if the pointer is still there. Only the background fill waits for 10 s ahead.
2. **The gate's edge cases.**
   - **Healthy** (the fill may run) means the player isn't stalled, and one of these holds:
     - at least 10 s is buffered ahead;
     - the player's cache is full (the existing `cacheFull` check stays, for high-bitrate files);
     - the buffer reaches the end of the file (so the last slots fill);
     - playback is paused.
   - An unknown buffer (`BufferedAhead` null) counts as not healthy unless the video is paused.
3. **Failed slots.**
   - A slot whose grab fails is retried once, in a second pass after the whole fill.
   - After a second failure it stays empty for this playback.
   - A hover on a failed slot shows only the time and doesn't trigger another grab.
   - The rule that any failure turns previews off goes, except when the hidden mpv can't open the stream at all.
   - The "slow frame" stop goes too: the 10 s buffer gate already protects playback.
4. **Server tiles.**
   - The slot is the manifest's interval: one slot per tile cell, using the manifest's own width and height.
   - Hover shows the cell at once if its sheet is loaded. If not, the box shows only the time, that sheet is fetched,
     and the cell shows if the pointer is still in it.
   - The 100 ms debounce and the stand-ins go here too.
   - No prefetching of other sheets, and no disk cache.
5. **Duration.** Slots are laid out on the server's duration (`PlaybackSource.Duration`), the same value as in the
   cache key. A hover past the last slot uses the last slot.
6. **The disk limit's accounting.**
   - Every saved thumbnail counts, including a half-filled video's.
   - "Recently played" is updated when a video opens, so the current video is the newest and is never evicted.
   - Eviction goes oldest first, regardless of whether a video is complete.
   - It runs when a video opens and whenever the limit is lowered in Settings (at once).
7. **Previews off.** With "Seek bar previews" off, nothing is read from or written to the preview cache. Lowering the
   storage limit in Settings still trims at once.

## Left to the builder

- JPEG encoding (SkiaSharp under Avalonia, or Avalonia's own encoder if it does JPEG) and decoding on the UI side.
- The on-disk layout inside a video's folder (one file per slot, or one packed file plus an index), as long as a
  crash mid-write never leaves a corrupt thumbnail that gets shown.
- How the recent-use order is stored (folder timestamps or a small index file).
- How much of `TrickplayService`, `FrameStore` and the hover/exact plumbing in `PlayerViewModel` is rewritten versus
  reshaped.
