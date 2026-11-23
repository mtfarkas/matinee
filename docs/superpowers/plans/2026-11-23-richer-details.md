# Richer details pages (issue #34) — plan

Spec: `docs/superpowers/specs/2026-11-23-richer-details-design.md`. TDD each step; `dotnet test` at the end.

1. **Core model.** `Person`, `PersonKind`; init-only extras on `MediaItemDetails`; three `IMediaServer` members; the
   fake server's delegates.
2. **Jellyfin mapping and calls.** DTO fields (`People`, `Studios`, `Taglines`, `CommunityRating`, `CriticRating`,
   `RemoteTrailers`, `LocalTrailerCount`); details call asks for them, playback-sources call doesn't (tests: request
   queries; people order, roles, merged crew, dropped producers and id-less people; photo refs; tagline; ratings;
   studios; remote trailers filtered to http/https). `GetSimilarAsync`, `GetLocalTrailersAsync`, `GetPersonItemsAsync`
   (tests: path, query, mapping).
3. **Labels.** `Labels.Rating`, `Labels.CriticRating`, `Labels.EndsAt` (tests).
4. **Details view-model.** People cards (open → shell person page), tagline, info line, facts, ends-at refresh with a
   fake clock, Similar row (movies only, after load, failure hides it, stale load ignored, cards follow user data),
   Trailer (local plays through the launcher from the start; remote opens the URL; none hides the button; failures
   notify).
5. **Views.** `PersonCard`, details page rows and lines; `ShellViewModel.OpenPerson`; `ShellContext.OpenUrl` wired in
   `AppServices`. View smoke test.
6. **Docs.** README features; deferred note (clickable genres, series page, manual checks against a real server);
   build + full test run; push; PR "Closes #34".
