# Player controls (next episode, pin, idle hide) — deferred

**Status:** 3 manual checks waiting on the owner, 4 minor findings open (minor 4 done). Plan:
`docs/superpowers/plans/2026-11-21-player-controls.md`.

## Manual checks (owner)

1. **Pinned window stays above other apps, with the controls still drawn over the video.** `MainWindow.axaml.cs`
   (`Topmost = _root.IsPinnedPlayback`). If the controls fall behind: also set `Topmost` on `PlayerOverlayWindow` from
   `PlayerViewModel.IsPinned` (in `PlayerView`).
2. **Pin, then fullscreen (F), then back: still on top.** Not testable headless; the reviewer expects it holds.
3. **Next button looks dimmed on the last episode.** Covered by `NextEpisodeButtonLooksDisabledOnTheLastEpisode`
   (opacity 0.4), but worth a look.

## Minor findings (from the final review)

1. **Next can clear another switch's spinner early.** `src/Matinee.App/Features/Player/PlayerViewModel.cs`
   (`PlayNextEpisodeAsync`, with `PlayEpisodeAsync` / `PlayNextNowAsync`). Picking an episode from the menu and then
   pressing Shift+N while it loads makes the session ignore the second switch, but its `finally` sets `IsLoading = false`
   mid-load. User sees: the spinner vanishes before the new episode starts. The same was already true of menu +
   "Play now". Fix: count loads (`IsLoading = _loads > 0`), or skip the command while the session is switching.
2. **Holding Shift+N can skip two episodes.** `PlayerViewModel.HandleKey` (NextEpisode case). Key-repeat events that
   arrive after a fast switch run Next again. Fix: ignore repeats for NextEpisode (track KeyUp, or a short cooldown).
3. **No test for the episode list arriving after start.** `tests/Matinee.App.Tests/PlayerViewModelTests.cs`.
   `HasNextEpisode` should flip false→true when `GetEpisodesAsync` completes late; the code path (`Changed` →
   `OnSessionChanged`) exists but is untested. Fix: hold the fake's episodes with a `TaskCompletionSource`.
4. **Done** in `docs/superpowers/plans/2026-11-23-windows-media-integration.md` (issue #32): media next track →
   next episode. **The media "next track" key isn't mapped.** `PlayerKeys.Map`. `Key.MediaNextTrack` → `PlayerCommand.NextEpisode`
   would be expected (play/pause is mapped). Not in the spec.
5. **Idle-hide trade-off.** `PlayerOverlayView.axaml` (`TitleArea`, `TopButtons`, `BottomContent`). The controls now
   hide while the pointer rests on a faded strip just next to a button; resting on the button itself keeps them.
   Accepted by the owner; revisit if it feels twitchy.
