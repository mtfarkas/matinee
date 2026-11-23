# Choosing between versions of an item (issue #33) — design

**Status:** approved by the requesting session's brief (issue #33 scope); calls marked *(my call)*.

## Why

Matinee never transcodes. When an item has several media sources (a 4K HDR remux and a 1080p copy), the only fix for
"this one won't play on my PC" is picking another version. Today `ItemMapper.ToPlaybackSource` always takes
`MediaSources[0]`, so the other versions can't be reached at all.

## Goals

- Map every media source, not just the first.
- Details page: a "Version" picker when there's more than one, each labelled with the server's name (when it has one),
  then resolution, HDR kind, video codec and file size ("Remux · 4K · Dolby Vision · HEVC · 58.2 GB").
- The chosen version drives everything downstream: the stream URL, the audio/subtitle pickers, trickplay and the preview
  cache (both keyed by `MediaSourceId`), and the `MediaSourceId` in playback reports.
- Next episode (autoplay, "Play next", in-player episode menu): pick the version most like the one playing, so choosing
  1080p for S1E1 doesn't drop back to a 4K file for S1E2 *(my call: this is the small, useful part of "remember per
  show")*.

## Non-goals

- A global "prefer ≤1080p / SDR" setting; remembering a pick per show across sessions. Left in the deferred note.
- Card play (Home/Library "Play" without opening details) keeps the server's first version.

## Approaches considered

1. **Details carries every source; planner picks for the next episode** *(chosen)*. `MediaItemDetails` keeps
   `Source` (the default) and gains `Versions` (all). `IMediaServer.GetPlaybackSourceAsync` becomes
   `GetPlaybackSourcesAsync` (all versions); `PlaybackPlanner.PlanAsync` takes an optional "like this one" source and
   picks with a pure, tested `MediaVersions.Closest`. Small surface; everything after `PlayRequest` already follows
   `request.Source`.
2. **Server-side pick by id.** `GetPlaybackSourceAsync(itemId, mediaSourceId)`. Works for the details page but can't
   match "the same kind of version" on a different episode (source ids differ per file), so next-episode stays broken.
3. **Persisted per-show memory of the version.** Bigger (store schema, matching rules, UI to forget); deferred.

## Design

- `Matinee.Core`: `MediaVersion(Name, Width, Height, VideoCodec, VideoRange, Size, Container)` and
  `PlaybackSource.Version` (optional). `MediaItemDetails.Versions` (optional; `Playable` falls back to `[Source]`).
- `MediaVersions.Closest(sources, like)`: no hint → first; else same server name → same height and range → tallest not
  taller than the hint → first.
- `Matinee.Jellyfin`: DTOs gain `Name`, `Size`, `Container` on sources and `Width`, `Height`, `VideoRange`,
  `VideoRangeType` on streams. The first video stream describes the version.
- `Matinee.App`: `Labels.Version(MediaVersion)`; `DetailsViewModel.Versions`/`SelectedVersion`/`HasVersions`.
  Switching version reloads the track pickers, keeping the current audio/subtitle pick by language
  (`PlaybackPlanner.Plan(..., keep)`), and updates the bitrate in the meta line. A reload of the page (e.g. coming back
  from the player) keeps the chosen version when it's still there.
- `PlaybackSession.PlayEpisodeAsync` passes the playing source as the hint.

## Left to the builder

Exact wording of labels for odd codecs; where the picker sits (above the track pickers, same style).
