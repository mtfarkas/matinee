# Episode menu redesign — deferred items

**Status:** all 4 minor review findings done (see each item); 1 open owner check (live app). Plan:
`docs/superpowers/plans/2026-11-21-episode-menu.md`; spec: `docs/superpowers/specs/2026-11-21-episode-menu-design.md`.

Fixed in the final review's fix pass (kept here for the record):
- **Done:** collapsed seasons built every row and queued every thumbnail on the first open. Rows are now bound to
  `SeasonGroup.Rows`, which is empty while collapsed (`CollapsedSeasonBuildsNoRows`, `ExpandingFillsRowsAndNotifies`).
- **Done:** the "Now playing" row showed the resume point from when the episode started as its progress. The current
  row now shows no progress bar (`CurrentRowShowsNoProgress`).
- **Done (owner-reported):** rows ran under the flyout's overlay scroll bar. The menu now has a 14 px right gutter.

## Owner checks (no live server or video run in this session)

The menu was checked only by headless Skia renders of the real overlay with fake data.

1. **Live run, open.** Play an episode from season 2 or later of a show with several seasons and specials, then open
   Episodes. Confirm:
   - real thumbnails load, and only for the expanded season;
   - expanding and collapsing seasons by clicking works and looks right on the video;
   - the current row is in view with "Now playing";
   - after finishing an episode and autoplaying the next, reopening shows the finished one as watched. This also
     checks that Jellyfin has applied the Stopped report by the time of the refetch.
   - On a long series, opening the menu doesn't stutter.

## Minor findings (from the final review)

1. **Done (`PlayerEpisodeMenuViewTests.CollapsedCurrentSeasonOpensScrolledToItsHeader`):** No scroll when the user collapsed the current season.
   - Where: `src/Matinee.App/Features/Player/PlayerOverlayView.axaml.cs:51`.
   - What's wrong: `IsExpanded` persists on the `SeasonGroup` until the next rebuild. If you collapse the current
     season and reopen the menu, the current row isn't built, so `ScrollToCurrentEpisode` finds nothing.
   - What you'd notice: the menu opens at the top, or wherever it last was, instead of at that season.
   - Fix idea: when there's no current row, scroll to the `Expander` whose group holds the current episode.
2. **Done (`EpisodeMenuBuilderTests.RebuildKeepsWhatTheUserOpenedOrClosed`, `PlayerEpisodeMenuViewTests.ListRefreshWhileOpenKeepsOpenSeasonsAndScroll`, `NewEpisodeWhileOpenIsScrolledTo`):** The menu rebuilds while the flyout is open.
   - Fixed by: a refresh for the same episode keeps each season open or closed as the user left it (the scroll offset then still fits);
     a new episode while the menu is open (autoplay, Next) scrolls to it.
   - Where: `src/Matinee.App/Features/Player/PlayerViewModel.cs:629`, together with the refetch's `Changed` in
     `src/Matinee.Core/Playback/PlaybackSession.cs:167`.
   - What's wrong: an episode change rebuilds the menu twice, once for the new current id and once when the refetch
     lands.
   - What you'd notice: if the menu is open during autoplay, or opened right after Next, a season you opened snaps
     shut and the scroll position jumps.
   - Fix idea: re-run `ScrollToCurrentEpisode` after a rebuild while `IsMenuOpen`, or hold refetch-only rebuilds
     until the menu closes.
3. **Done (commit 9684734, `PlaybackSessionEpisodeTests.EpisodeListAppliedOnTheSessionThread`):** `FetchEpisodesAsync` relied on the captured UI context.
   - Where: `src/Matinee.Core/Playback/PlaybackSession.cs:167`.
   - What's wrong: it sets `Episodes` and raises `Changed` after an await without going through `Post`. The segments
     fetch does go through `Post`. It's correct today because every caller of `StartAsync` runs on the UI thread.
   - What you'd notice: nothing now. A future `ConfigureAwait(false)` up the chain would raise `Changed` off the UI
     thread on every episode.
   - Fix idea: apply the result through `Post`, as `ResolveWhenFetchedAsync` does.
4. **Done (`EpisodeMenuBuilderTests.EpisodeNumberWithoutSeasonShowsJustTheNumber`):** A row with only an episode number lost it.
   - Where: `src/Matinee.App/Features/Player/EpisodeMenu.cs:27`.
   - What's wrong: `Labels.EpisodeCode` needs both the season and episode numbers.
   - What you'd notice: in the "Other" group, an episode with a number but no season shows only its name. The old
     menu showed "E5 · Name".
   - Fix idea: fall back to "E5" when only the episode number is known.
