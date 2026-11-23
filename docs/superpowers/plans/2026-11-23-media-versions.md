# Media versions (issue #33) — plan

Spec: `docs/superpowers/specs/2026-11-23-media-versions-design.md`. TDD each step; `dotnet test` at the end.

1. **Core model + picker logic.** Add `MediaVersion`, `PlaybackSource.Version`, `MediaItemDetails.Versions/Playable`,
   `MediaVersions.Closest` (tests: no hint, name match, height+range, tallest-not-taller, fallback).
2. **Jellyfin mapping.** DTO fields; `ItemMapper.ToPlaybackSources` maps all sources (tests: two sources → two
   `PlaybackSource`s with their own streams, stream URL, trickplay and version info); `ToDetails` fills `Versions`.
   `IMediaServer.GetPlaybackSourcesAsync` replaces `GetPlaybackSourceAsync`; update the fake and tests.
3. **Planner + session.** `PlanAsync(item, resume, ct, like)` uses `Closest`; `Plan(..., keep)` keeps a pick.
   `PlaybackSession.PlayEpisodeAsync` passes `Current.Source` (test: next episode gets the matching version and the
   report carries its `MediaSourceId`).
4. **Details page.** `Labels.Version` (tests), `VersionOption`, picker in `DetailsView.axaml`, VM switching (tests:
   hidden with one version, switching changes tracks/meta and the launched request's source, reload keeps the pick).
5. **Docs.** README feature line; deferred note with manual checks; build + full test run; push; PR "Closes #33".
