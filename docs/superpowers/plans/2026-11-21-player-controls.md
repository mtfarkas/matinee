# Player controls: next episode, pin on top, idle hide — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A next-episode icon button (Shift+N), a pin-on-top toggle, and controls/cursor that hide after 3 s of rest in a
normal window.

**Architecture:** Core's `PlaybackSession` gains the "next episode from here" value and a method that plays it through
the existing switch. `PlayerViewModel` exposes commands and `IsPinned`; `RootViewModel` mirrors `IsPinned` the way it
mirrors fullscreen, and `MainWindow` applies it as `Topmost`. The overlay view filters pointer moves whose screen
position didn't change before telling the view model.

**Tech Stack:** .NET, Avalonia 11, CommunityToolkit.Mvvm, xUnit (+ Avalonia.Headless), FakeTimeProvider.

**Spec:** `docs/superpowers/specs/2026-11-21-player-controls-design.md`

## Global Constraints

- Next button: icon only (skip-to-next glyph), bottom bar right after Forward; tooltip "Next episode (Shift+N)".
- Next goes to `NextEpisodeResolver.Next(Episodes, Current.Item.Id)` — the same episode autoplay picks.
- Next is visible only for episodes; disabled when there is no next episode or the list hasn't loaded.
- Pin: top bar beside the subtitles button; hidden in fullscreen; off when the player closes; not persisted.
- Idle hide keeps today's 3 s delay and "keep" rules (paused, menu open, pointer over the bars).
- Player buttons stay non-focusable (`Button.player` style).

## Review Focus

- Pressing Next (button or Shift+N) twice quickly: one switch, not two (session's `_switching` guard) — test in Task 1.
- Pressing Next while the end screen countdown runs: plays the next episode once, countdown gone — test in Task 1.
- Next on a movie or the last episode: nothing happens, no exception — test in Task 1/2.
- Pin then fullscreen then exit fullscreen: window still on top; pin then close the player: window no longer on top — test in Task 3.
- Pointer leaves and re-enters at the same screen spot: counts as movement (filter resets on exit) — test in Task 4.

---

### Task 1: Session — next episode at any point

**Files:**
- Modify: `src/Matinee.Core/Playback/PlaybackSession.cs`
- Test: `tests/Matinee.Core.Tests/PlaybackSessionEpisodeTests.cs`

**Interfaces:**
- Produces: `public MediaItem? NextEpisode { get; }` (computed: `NextEpisodeResolver.Next(Episodes, Current.Item.Id)`;
  null for movies / last episode / episodes not loaded); `public Task PlayNextEpisodeAsync()` (plays `NextEpisode`
  through `PlayEpisodeAsync(…, CancellationToken.None)`; completed task when null). `Changed` already fires when
  `Episodes` or `Current` change, so no new event.

- [ ] **Step 1: Write the failing tests**
  - `NextEpisodeIsKnownMidEpisode`: `Play(E1)` → `Assert.Equal(E2, session.NextEpisode)`.
  - `NextEpisodeCrossesSeasons`: `Play(E2)` → `Assert.Equal(E3, session.NextEpisode)`.
  - `NoNextEpisodeForLastOrMovie`: `Play(E3)` → null; `Play(Movie())` → null.
  - `PlayNextEpisodePlaysItMidEpisode`: `Play(E1)`, `At(5 min, 24 min)`, `await session.PlayNextEpisodeAsync()` →
    `session.Current.Item.Id == "ep2"`, `Player.Loads.Count == 2`.
  - `PlayNextEpisodeTwiceLoadsOnce`: start two calls without awaiting between, `await Task.WhenAll` → `Player.Loads.Count == 2`.
  - `PlayNextEpisodeDuringCountdownStopsIt`: `EndOfFile`, then `PlayNextEpisodeAsync()`, then `Time.Advance(10 s)` →
    `Player.Loads.Count == 2`, `session.Next` null.
  - `PlayNextEpisodeOnLastDoesNothing`: `Play(E3)`, call → `Player.Loads` single.
- [ ] **Step 2:** `dotnet test tests/Matinee.Core.Tests --filter PlaybackSessionEpisodeTests` → fails to compile.
- [ ] **Step 3:** Implement the property and method.
- [ ] **Step 4:** Same command → PASS.
- [ ] **Step 5:** Commit `feat(playback): the session knows the next episode at any point`.

### Task 2: Player — next-episode button and Shift+N

**Files:**
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs`, `PlayerKeys.cs`, `PlayerOverlayView.axaml`
- Modify: `src/Matinee.App/Theme/Icons.axaml` (add `IconNext`: triangle + bar, 24×24, e.g. `M6,5 L16,12 L6,19 Z M18,5 V19`)
- Test: `tests/Matinee.App.Tests/PlayerViewModelTests.cs`, `PlayerKeysTests.cs`

**Interfaces:**
- Consumes: `PlaybackSession.NextEpisode`, `PlaybackSession.PlayNextEpisodeAsync()`.
- Produces: `PlayerCommand.NextEpisode`; `[ObservableProperty] bool HasNextEpisode` (set in `OnSessionChanged`);
  `[RelayCommand(CanExecute = nameof(HasNextEpisode))] Task PlayNextEpisodeAsync()` → `PlayNextEpisodeCommand`
  (sets `IsLoading` around the call like `PlayEpisodeAsync`).

- [ ] **Step 1: Failing tests**
  - Keys: `Assert.Equal(PlayerCommand.NextEpisode, PlayerKeys.Map(Key.N, KeyModifiers.Shift))`; `Key.N` with `None` stays null.
  - VM `NextEpisodeButtonPlaysTheNextEpisode`: `Started()` → `HasNextEpisode` true; execute command → `_player.Loads`
    last is ep2; title "Show · S1 E2".
  - VM `NoNextEpisodeOnLastOrMovie`: `Started(S2E1)` and `Started(Movie())` → `HasNextEpisode` false,
    `PlayNextEpisodeCommand.CanExecute(null)` false.
  - VM `ShiftNPlaysNext`: `HandleKey(Key.N, KeyModifiers.Shift)` → true, ep2 loaded.
- [ ] **Step 2:** `dotnet test tests/Matinee.App.Tests --filter "PlayerViewModelTests|PlayerKeysTests"` → fails.
- [ ] **Step 3:** Implement; in the axaml insert a `Button.player` at grid column 3 (after Forward; shift the clock to 4,
  spacer to 5, and so on; `ColumnDefinitions="Auto,Auto,Auto,Auto,Auto,*,Auto,Auto,Auto"`), `IsVisible="{Binding IsEpisode}"`,
  `Command="{Binding PlayNextEpisodeCommand}"`, tooltip per Global Constraints. Disabled look: the default
  disabled opacity is enough.
- [ ] **Step 4:** Same command → PASS; `ViewSmokeTests` still pass.
- [ ] **Step 5:** Commit `feat(player): next-episode button and Shift+N`.

### Task 3: Pin on top

**Files:**
- Modify: `PlayerViewModel.cs`, `PlayerOverlayView.axaml`, `Icons.axaml` (add `IconPin`), `src/Matinee.App/Navigation/RootViewModel.cs`, `src/Matinee.App/MainWindow.axaml.cs`
- Test: `tests/Matinee.App.Tests/PlayerViewModelTests.cs`, `RootViewModelTests.cs`

**Interfaces:**
- Produces: `PlayerViewModel`: `[ObservableProperty] bool IsPinned { get; set; }`, `[RelayCommand] TogglePin()`.
  `RootViewModel`: `[ObservableProperty] bool IsPinnedPlayback { get; private set; }`, mirrored in
  `OnPlayerPropertyChanged`, reset to false in `OnPlayerClosed`. `MainWindow`: `Topmost = _root.IsPinnedPlayback` on change.

- [ ] **Step 1: Failing tests**
  - `TogglePinFlipsIsPinned` (VM).
  - `RootMirrorsPinAndDropsItWhenThePlayerCloses` (root): `ShowPlayer(vm)`, `vm.IsPinned = true` →
    `root.IsPinnedPlayback` true; close the player (`await vm.CloseAsync()`, then `Dispatcher.UIThread.RunJobs()` if
    `OnUi` posts) → false.
- [ ] **Step 2:** run the two test classes → fail.
- [ ] **Step 3:** Implement. Top bar button: `Button.player`, before `EpisodesButton`, `Command="{Binding TogglePinCommand}"`,
  `IsVisible="{Binding !IsFullscreen}"`, tooltip "Keep on top"; pinned state shown by an accent stroke
  (`Classes.pinned="{Binding IsPinned}"` + `Button.player.pinned Path.icon { Stroke: AccentBrush }`).
  Pin glyph e.g. `M9,4 H15 M10,4 V10 L7,14 H17 L14,10 V4 M12,14 V20`.
- [ ] **Step 4:** tests PASS.
- [ ] **Step 5:** Manual check (owner): pinned window stays above another app, overlay controls still drawn over the
  video; fullscreen and back keeps it on top. If the overlay falls behind, set `Topmost` on the overlay window too
  (in `PlayerView`, from `PlayerViewModel.IsPinned`).
- [ ] **Step 6:** Commit `feat(player): pin the window on top during playback`.

### Task 4: Idle hide in a normal window

> **Revised during execution (owner-approved):** the trace showed no synthetic moves, and the controls did hide in a
> normal window. The likely cause of "never hides" is the bars' faded strips counting as "over the controls". Done
> instead: only the title, the top buttons and the bottom content (seek bar + buttons) hold the controls up
> (`TitleArea`, `TopButtons`, `BottomContent`); test `OnlyTheBarsContentKeepsTheControlsUp`. The filter below was not built.

**Files:**
- Create: `src/Matinee.App/Features/Player/PointerMotionFilter.cs`
- Modify: `PlayerOverlayView.axaml.cs`, `PlayerOverlayWindow.cs`
- Test: `tests/Matinee.App.Tests/PointerMotionFilterTests.cs`

**Interfaces:**
- Produces: `public sealed class PointerMotionFilter { public bool Moved(PixelPoint screen); public void Reset(); }` —
  first call true; then true only when `screen` differs from the last one; `Reset()` makes the next call true.

- [ ] **Step 1: Confirm the cause.** Temporary trace in `PlayerOverlayView`'s `PointerMoved`: append
  `{timestamp} {screen point}` to `%LOCALAPPDATA%\Matinee\logs\pointer-trace.log`. Run the app windowed, play a video,
  rest the pointer over the video ≥10 s. Expected: repeated lines with an unchanged point → synthetic moves confirmed.
  If no lines appear, stop and debug `IsPointerOverControls`/timer instead (superpowers:systematic-debugging) and
  revise this task. Remove the trace before committing.
- [ ] **Step 2: Failing tests** `FirstMoveCounts`, `SamePointDoesNotCount`, `NewPointCounts`, `ResetMakesSamePointCount`.
- [ ] **Step 3:** `dotnet test tests/Matinee.App.Tests --filter PointerMotionFilterTests` → fail.
- [ ] **Step 4:** Implement the filter; view: `PointerMoved` → `if (_motion.Moved(this.PointToScreen(e.GetPosition(this)))) _vm?.OnPointerMoved();`
  `PointerExited` on the window (or view) → `_motion.Reset()`.
- [ ] **Step 5:** tests PASS; re-run the manual check: controls and cursor hide after 3 s windowed; moving shows them.
- [ ] **Step 6:** Commit `fix(player): controls hide in a normal window (ignore moves that don't move)`.

### Task 5: Verify and record

- [ ] `dotnet build` (no warnings as errors broken) and `dotnet test` for the whole solution → all pass.
- [ ] Write `docs/superpowers/notes/2026-11-21-player-controls-deferred.md` with any open manual checks or findings
  (per CLAUDE.md), commit.
