# Media versions (issue #33): deferred items

**Open:** 1 manual check (owner), 5 follow-ups. Nothing blocking.

What shipped: every media source is mapped (`ItemMapper.ToPlaybackSources`); the details page shows a "Version" picker
when there are two or more; the chosen version drives the stream, track pickers, trickplay/preview cache and the
`MediaSourceId` in playback reports; the next episode (autoplay, "Play next", the episode menu) plays the version most
like the one playing (`MediaVersions.Closest`). Spec: `docs/superpowers/specs/2026-11-23-media-versions-design.md`.

## Manual check

1. **Open: check against the real server.** Needs a movie with two versions (e.g. `Film - 2160p.mkv` and
   `Film - 1080p.mp4` in one folder) and, ideally, a show whose episodes each have two versions.
   - The details page shows "Version" with both, labelled sensibly (name, 4K/1080p, HDR kind, codec, size).
   - Pick the second version, play: mpv plays that file (check the resolution), the audio/subtitle lists are that
     file's, seek-bar previews appear (if trickplay exists for that version) and match the picture.
   - Jellyfin's Dashboard → Activity / "Now playing" shows the chosen version, and the resume point and watched mark
     land on the item after stopping.
   - Back on the details page after closing the player, the picker still shows the chosen version.
   - On the show: pick 1080p for an episode, let autoplay run to the next one: it should play the 1080p version too.

## Follow-ups

1. **Open: card play always takes the server's first version.** `src/Matinee.App/Features/Shell/ShellViewModel.cs:243`
   plans without a hint. The user would notice that "Play" on a Home/Library card (or Continue Watching) starts the 4K
   file even after they chose 1080p on the details page. Fix idea: follow-up 2 or 3 gives a hint to pass here.
2. **Open: no per-show memory of the version.** The choice lives on the details page and carries across episodes only
   within one player session (`src/Matinee.Core/Playback/PlaybackSession.cs:366`). Opening the next episode's page
   later starts at the first version again. Fix idea: store the chosen version's name, height and range next to the
   series' track memory (`TrackMemoryStore`) and use it as the `like` hint in `PlaybackPlanner.PlanAsync` and as the
   details page's default.
3. **Open: no "prefer up to 1080p / SDR" setting.** Optional in the issue; not done. Fix idea: a setting that builds a
   synthetic `MediaVersion` hint (height 1080, range SDR) for `MediaVersions.Closest` when there's no other hint.
4. **Open: chapters and segments come from the primary item.** `src/Matinee.Jellyfin/Mapping/ItemMapper.cs:129` maps
   `dto.Chapters` for every version, and `GetSegmentsAsync` asks by item id. Jellyfin keeps an alternate version as its
   own item (its source id is that item's id), so a different cut (extended, director's) would show the primary's
   chapter marks and skip-intro times. Fix idea: when a non-first version is chosen, fetch chapters/segments for the
   version's own item id.
5. **Open: duration prefers the item's runtime over the version's.** `src/Matinee.Jellyfin/Mapping/ItemMapper.cs:139`
   uses `dto.RunTimeTicks ?? source.RunTimeTicks`. For a version with a different length, the progress bar and
   "watched" threshold use the wrong length until mpv reports the real duration (usually within a second). Fix idea:
   prefer `source.RunTimeTicks`, after checking servers fill it for every source.
