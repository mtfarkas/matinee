# Plan 2 feedback from the first manual pass (2026-11-17)

**Status 2026-11-18:** items 1–4 and all six Important review findings are done on `feature/browsing`.

**Status 2026-11-19:** every Minor review finding below is done (plan 5, `docs/superpowers/plans/2026-11-19-matinee-deferred-minors.md`), and the ComboBox teardown check is pinned by a test.

Found by the user against the real server. Work on these later; nothing here is started.

## Bug

- **Resolved 2026-11-18.** Every subtitle track in that show is tagged `eng`, so language-only memory always fell back to the first full English track ("Stylized") instead of the picked one. Memory now also keeps the track's title tag and matches it with bracketed credits ignored (approved; recorded in the design doc). Existing memory entries have no title, so the subtitle needs to be picked once more per show.

1. **The subtitle picked from memory is the wrong track.** Audio memory works. For a show with several English subtitle tracks, the details page preselected "English Dubtitles [Hikari/Ghosty64] - ASS" instead of the one the user picked. The other tracks were Stylized / Signs-Songs-Titles (forced) / Basic (SUBRIP), plus a Japanese track.
   - **Likely cause (not yet verified):** track memory stores only *language + mode*, which the design specifies ("by language, not by track index"). With several full English tracks, `TrackSelector` takes the first non-forced English one, so it can't tell "Stylized" from "Basic" from "Dubtitles". The Dubtitles track's language tag should also be checked (it may not be `eng`).
   - **Possible fix:** also remember the picked track's title (or codec + title words) as a tiebreaker within the language, still never the index. This changes a design "my call" (track memory), so propose it to the user before changing it.

## UX changes

2. **A custom title bar** instead of the native window frame. This interacts with the video overlay window from the plan 1 spike (WM_NCACTIVATE handling, fullscreen), so plan it together with plan 3's player window. **Plan 3:** the player keeps this title bar above the video in windowed playback (user decision, 2026-11-18) and hides it in fullscreen; the overlay window sits below it. Still to check by hand: the activation handling with the drawn caption buttons, and fullscreen with them.
3. **A visible back button** on pushed pages (series, season, details). Esc, mouse back and Alt+Left work, but there's no visual cue.
4. **Search results for episodes** show only the show's title, so the user can't tell what matched. Show the episode name (and "S1 E2") on episode results, at least.

## Final branch review (Opus, 2026-11-17): "with fixes", 0 Critical

The fix pass hasn't started. Each fix gets a failing test first. The executor's ledger with all rulings is in `.superpowers/sdd/2026-11-17-matinee-browsing/progress.md` (kept until the fix pass is done).

**Important:**

1. **The grid ignores the real width.** `LoadAsync` always reflows to the 1100 px default, so a maximized window shows 6 columns instead of 10. Fix: remember the last reported width.
2. **A failed grid page never retries.** Slots are cached, so `Get` is never called again. Also, a 401 during a page fetch skips `SessionGuard` and leaves silent placeholders.
3. **The rail never gets its libraries if the Pi was down at launch.** Home's Retry recovers, but the rail doesn't.
4. **Unhandled exceptions in commands crash the app:**
   - login timeout or a non-JSON reply;
   - play on a card or Continue for an item with no media source;
   - a throw from `WriteToken` in the `async void` `OnSignedIn`;
   - an `IOException` on sign-out delete.
   Also consider a global dispatcher exception handler.
5. **The old shell is never closed.** A late 401 from it can delete the *new* token after a re-login. Fix: a guard per session (or a generation check), and reset the shell's navigator when it's replaced.
6. **Evicted bitmaps aren't disposed** (`disposeEvicted: false`), and native Skia memory may grow without bound while scrolling. Measure in a Release build. If needed, dispose evicted bitmaps nothing displays, or add GC memory pressure.

**Minor (deferred unless cheap):**
- **Done in plan 3:** Esc navigates back while a ComboBox dropdown is open (Esc now goes back on the bubble route; `KeyRoutingTests`).
- **Done in plan 4:** `IsLoading` isn't shown anywhere, so slow loads look like hangs (a loading line along the top of the page).
- **Done in plan 5:** `DiskImageCache` race edge cases (`JoiningACancelledDownloadStartsANewOne`, `ConcurrentEvictionsCountEachFileOnce`, `UnwritableCacheReturnsNull`; an evicted file is downloaded again, `EvictedFileIsDownloadedAgain`).
- **Done in plan 4:** `RemoteImage` reads DPI scaling before the image is attached, so posters can come out blurry at 125–150 %.
- **Done in plan 5:** Root factories run off the UI thread (`ShowLoginFromABackgroundThreadBuildsOnTheUiThread`).
- **Done in plan 5:** Fire-and-forget faults go unobserved (`TaskExtensions.Forget`, reported as "Something went wrong.").
- **Done in plan 5:** One Quick Connect poll timeout stops polling (`QuickConnectPollTimeoutKeepsPolling`).
- **Done in plan 5:** Dead placeholder view models are still there (deleted).
- **Done in plan 5:** The startup test is weaker than its name (now `StartupDefersNetworkUntilAfterTheFirstRenderPass`).
- **Done in plan 4:** Ctrl+F doesn't refocus the search box.
- **Done in plan 5:** Small catch and dispose gaps (file catches cover access errors; cancellation sources disposed).

**Check by hand (done in plan 5):** change subtitles on an episode, go back, reopen. Make sure tearing down the ComboBox doesn't write a null pick into track memory. Pinned by `TearingDownThePickersKeepsSeriesMemory`, and a null pick never reaches the memory.
