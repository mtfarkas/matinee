# Library browsing (issue #35) — plan

Spec: `docs/superpowers/specs/2026-11-23-library-browsing-design.md`. TDD each step; `dotnet test` at the end of each PR.

## PR 1 — filters, A–Z, genre grid ("Part of #35")

1. **Query model.** `YearRange`, `LibraryQuery.Genres/OfficialRatings/Years/NameLessThan`, value equality,
   `HasFilters`, `FilterCount` (tests in Core).
2. **Query params.** `genres=`, `officialRatings=` (pipe-joined, escaped), `years=` (comma list), `nameLessThan=`
   (tests in `LibraryQueryTests`).
3. **Filter options.** `LibraryFilterOptions`, DTO, `IMediaServer.GetFilterOptionsAsync`, `GetItemsAsync` (no parent);
   Jellyfin implementation + tests with the stub handler; fake server support.
4. **UI state.** `LibraryQueryFile` new nullable fields; round-trip and old-file tests.
5. **Library view model.** Filter state restored/saved, options loaded on open (`FilterOptions`, retry on flyout open),
   toggle commands, clear, empty message, A–Z `Letters`/`ShowsLetters`/`JumpToAsync` + `ScrollToIndex` (tests).
6. **View.** Filter flyout, count badge, jump bar, scroll handling; smoke test that it builds and binds.
7. **Genre grid.** `LibraryViewModel.ForGenre`, `ShellViewModel.OpenGenre` (tests).
8. **Docs.** README features; deferred note (manual checks, #34 wiring); build + tests; push; PR.

## PR 2 — play queue and bulk watched ("Closes #35"), stacked on PR 1

1. **PlayQueue + builders** (tests: order, unplaced specials dropped, shuffle keeps the set, After/Contains).
2. **Session.** `PlayRequest.Queue`; `NextEpisode` and end handler use the queue; dropping it when leaving it (tests).
3. **Shell.** `PlayQueueAsync(queue)`; series/season Play all + Shuffle; collection Play all + Shuffle paging the
   grid's query and expanding shows (tests).
4. **Bulk watched.** `UserDataHub.SetPlayedAsync(list)` with partial revert (tests); "Mark watched up to here" on
   season page episode cards; Continue follows (tests).
5. **Player label** for a movie up next (test).
6. **Docs.** README; deferred note additions; build + tests; push; PR.
