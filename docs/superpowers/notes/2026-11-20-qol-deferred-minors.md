# QoL pass (plan 9): deferred minors

From the final whole-branch review of `feature/qol-pass` (2026-11-20). None breaks normal use; all are open.

1. **Spinner vanishes during a quick second sort change.** `LibraryViewModel.LoadAsync` with
   `PageViewModel.RunLoadAsync`: a superseded load that finishes sets `IsLoading = false` while the newer load still runs,
   so the spinner disappears over an empty grid. The per-query linked `CancellationTokenSource` (`_queryLifetime`) is
   never disposed, so each query change leaves a registration on the page token.
2. **Stale cards created lazily in library grids.** Slots realized after a watched/favorite change build their card from
   the `PagedItemSource` page cache, which still has the old `Played`/`IsFavorite`. Fix idea: a small per-page overlay of
   hub changes applied when a card is made.
3. **A null entry in `ui-state.json` crashes a grid.** `UiStateStore.ToQuery` (`src/Matinee.Core/Settings/UiState.cs`)
   throws on a hand-edited `{"Queries": {"x": null}}`, which crashes `LibraryViewModel`'s constructor. Skip null values
   (the store's contract is "corrupt = empty").
4. **Synchronous write on the UI thread per toolbar click.** `UiStateStore.SaveQuery` writes (with flush) synchronously.
   Fine on SSD; consider fire-and-forget.
5. **The hidden mpv's idle loop is slow to drain events.** `MpvFrameGrabber.Loop` handles one mpv event per 10 ms while
   idle; drain until `None` so log bursts can't back up.
6. **`MpvFrameGrabber.Destroy()` isn't time-limited.** It runs inline after a successful join, so a slow
   `mpv_terminate_destroy` isn't capped by the 5 s bound.
7. **The collection index never refreshes during a session.** `CollectionIndex.Invalidate()` exists but nothing calls it;
   collections edited in Jellyfin's web app show after a restart. The reviewer suggests calling it from an item page's
   Retry (the spec's example).
8. **Closing while minimized forgets "maximized".** `MainWindow.SavePlacement` saves `Maximized = false` when the window
   is minimized, even if it was maximized before. A mixed-DPI restore (width set with the target screen's scaling before
   show) may drift; check during the pending manual relaunch test.
9. **One reflection binding.** The sort `ComboBox` in `LibraryView.axaml` uses `ReflectionBinding` for
   `SelectedValueBinding`; it would break a future ahead-of-time (trimmed) build.
10. **Hub unsubscribe relies on `base.OnClosed()`.** `ServerPageViewModel.OnClosed` (`ShellContext.cs`) unsubscribes from
    `UserDataHub`; a future page overriding `OnClosed` without calling base would leak. Make it sealed with a separate
    hook.
11. **README layout section doesn't list `spikes/TrickplaySpike`.**

Also untested live (not code defects): the server-trickplay path (the owner's server has trickplay off), real HDR look,
4K HEVC numbers, and window placement on real monitors.
