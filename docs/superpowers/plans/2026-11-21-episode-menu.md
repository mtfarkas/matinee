# Player Episode Menu Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The player's Episodes flyout becomes collapsible seasons of rich episode rows (thumbnail, code, name,
2-line overview, watched/progress, "Now playing"), scrolled to the current episode, with marks kept fresh by
refetching the episode list on every episode start.

**Architecture:** Three layers, one task each. `PlaybackSession` (Core) refetches the series' episodes on each
`StartAsync`. `EpisodeMenuBuilder` (App, pure) turns the list into `SeasonGroup`/`EpisodeEntry` models with
everything the row template binds to. `PlayerOverlayView` renders them and scrolls to the current row on open.

**Tech Stack:** .NET / C#, Avalonia (Fluent), CommunityToolkit.Mvvm, xUnit.

**Spec:** `docs/superpowers/specs/2026-11-21-episode-menu-design.md`

## Global Constraints

- Badge copy: **"Now playing"** (existing `Border.nowViewing` style).
- Code line: `Labels.EpisodeCode` ("S2 E5"); null without both numbers → the line is not shown.
- Overview: at most 2 lines, `CharacterEllipsis`; hidden when null/empty. Name: 1 line, ellipsis.
- Thumbnail ≈120×68 (±10%), image = `Landscape ?? Backdrop`, placeholder icon behind it as on cards.
- Watched/progress: same visuals and rules as cards (`Labels.Progress`, `Played`, `Border.badge.watched`, `ProgressBar.thin`).
- Season order and titles unchanged: numbered ascending, `0` → "Specials", null → "Other" (last).
- Flyout ≈460 wide, `MaxHeight` 480, placement `BottomEdgeAlignedRight` unchanged.
- No extra server request on menu open; one `GetEpisodesAsync` per episode start.

## Review Focus

1. Refetch fails mid-binge (server blip) → menu, next button and autoplay keep the previous list. Test: Task 1 `RefetchFailureKeepsPreviousList`.
2. Refetch slow and the user switches again before it lands → the older result never overwrites the newer. Test: Task 1 `StaleRefetchIsDropped`.
3. Current episode is a special or has no season → its group ("Specials"/"Other") is the expanded one. Test: Task 2 `CurrentSpecialExpandsSpecials`.
4. Episode with no numbers, no overview, no image → no empty code/overview lines, placeholder shows. Test: Task 2 `EntryWithoutNumbersOrOverview`.
5. Countdown ticks must not rebuild the menu (would collapse what the user opened). Covered by the existing `EpisodeMenuIsNotRebuiltOnCountdownTicks`, which must stay green.

---

### Task 1: Refetch episodes on every episode start

**Files:**
- Modify: `src/Matinee.Core/Playback/PlaybackSession.cs` (`StartAsync` ~L100–121, `FetchEpisodesAsync` ~L156–168)
- Test: `tests/Matinee.Core.Tests/PlaybackSessionEpisodeTests.cs`

**Interfaces:**
- Produces: unchanged public surface. `Episodes` is replaced (new list instance) and `Changed` raised each time a
  refetch succeeds; `Episodes` is untouched while a refetch is in flight or after it fails.

- [ ] **Step 1: Rewrite and add the tests**

Replace `EpisodesFetchedOncePerSession` with `EpisodesRefetchedOnEachStart`; add the others:

```csharp
[Fact]
public async Task EpisodesRefetchedOnEachStart()
{
    var session = await Play(E1);
    var watched = E1 with { Played = true };
    Server.Episodes = _ => [E3, watched, E2];

    await session.PlayEpisodeAsync(E2, CancellationToken.None);

    Assert.Equal(2, Count(nameof(IMediaServer.GetEpisodesAsync)));
    Assert.Equal([E3, watched, E2], session.Episodes);
}

[Fact]
public async Task RefetchComesAfterStoppedReport()
{
    var session = await Play(E1);
    await session.PlayEpisodeAsync(E2, CancellationToken.None);

    var calls = Server.Calls.ToList();
    var stopped = calls.FindIndex(c => c.StartsWith("ReportPlaybackStopped", StringComparison.Ordinal));
    var refetch = calls.FindLastIndex(c => c.StartsWith(nameof(IMediaServer.GetEpisodesAsync), StringComparison.Ordinal));
    Assert.True(stopped >= 0 && refetch > stopped);
}

[Fact]
public async Task RefetchFailureKeepsPreviousList()
{
    var session = await Play(E1);
    Server.Throws[nameof(IMediaServer.GetEpisodesAsync)] = new HttpRequestException("down");

    await session.PlayEpisodeAsync(E2, CancellationToken.None);

    Assert.Equal([E3, E1, E2], session.Episodes);
    Assert.Equal(E3, session.NextEpisode);
}

[Fact]
public async Task StaleRefetchIsDropped()
{
    // Hold the refetch from the E2 start; switch to E3 (whose fetch returns at once); then release the E2 one.
    // session.Episodes must end as the E3-start result.
}

[Fact]
public async Task ListKeptWhileRefetchInFlight()
{
    // Hold the refetch from the E2 start via Server.BeforeCall; while held, session.Episodes is still [E3, E1, E2].
}

[Fact]
public async Task AutoplayUsesRefetchedList()
{
    // Play E1; set Server.Episodes to [E1, E2, X, E3] with X = Episode("epX", 1, 3); PlayEpisodeAsync(E2);
    // EndOfFile → session.Next!.Episode == X (the first list would have given E3).
}
```

The three sketched tests use `Server.BeforeCall` (a `TaskCompletionSource` gate keyed on the member name and a call
counter) to hold one specific `GetEpisodesAsync`; assertions as in the comments. Check the "ReportPlaybackStopped"
prefix against `FakeMediaServer`'s member name and use the real one.

- [ ] **Step 2: Run, expect the new tests to fail**

Run: `dotnet test tests/Matinee.Core.Tests --filter FullyQualifiedName~PlaybackSessionEpisodeTests`
Expected: `EpisodesRefetchedOnEachStart`, `RefetchComesAfterStoppedReport`, `AutoplayUsesRefetchedList`, `StaleRefetchIsDropped` fail (count 1 / old list); the rest pass.

- [ ] **Step 3: Implement in `PlaybackSession`**

- `StartAsync`: when `request.Item.SeriesKey()` is non-null, always set `_episodes = FetchEpisodesAsync(seriesId, _generation)` (drop the `_episodes is null` guard). Keep it before `_player.LoadAsync` as now.
- `FetchEpisodesAsync(string seriesId, int generation)`: on success, assign `Episodes` and raise `Changed` only if `!Superseded(generation)`; on failure (or superseded) leave `Episodes` alone. Return the fetched list on success, the current `Episodes` otherwise, so `OnEndedAsync`'s `await _episodes` gets the freshest usable list.
- Keep the existing thread behaviour for assigning `Episodes` (as the current fetch does).

- [ ] **Step 4: Run, expect pass**

Run: `dotnet test tests/Matinee.Core.Tests`
Expected: all pass, including `MovieHasNoEpisodes` (0 fetches) and the existing failure test near L279.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.Core/Playback/PlaybackSession.cs tests/Matinee.Core.Tests/PlaybackSessionEpisodeTests.cs
git commit -m "feat(player): refetch the episode list on every episode start"
```

---

### Task 2: Episode menu models and builder

**Files:**
- Create: `src/Matinee.App/Features/Player/EpisodeMenu.cs` (the two models + builder)
- Modify: `src/Matinee.App/Features/Player/SeekMark.cs` (remove `SeasonGroup`, `EpisodeEntry`)
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`BuildEpisodeMenu` ~L667 → call the builder)
- Test: `tests/Matinee.App.Tests/EpisodeMenuBuilderTests.cs`; update `tests/Matinee.App.Tests/PlayerViewModelTests.cs` `EpisodeMenuGroupsBySeasonAndMarksCurrent` (L379)

**Interfaces:**
- Produces (all in `Matinee.App.Features.Player`):

```csharp
public sealed class SeasonGroup(string title, IReadOnlyList<EpisodeEntry> episodes, bool isExpanded)
{
    public string Title { get; }
    public IReadOnlyList<EpisodeEntry> Episodes { get; }
    public bool IsExpanded { get; set; }   // two-way bound by the view; initial = holds the current episode
}

public sealed record EpisodeEntry(MediaItem Episode, bool IsCurrent)
{
    public string? Code { get; }           // Labels.EpisodeCode(Episode)
    public bool HasCode { get; }
    public string Name { get; }            // Episode.Name
    public string? Overview { get; }       // Episode.Overview
    public bool HasOverview { get; }       // !string.IsNullOrWhiteSpace(Overview)
    public ImageRef? Image { get; }        // Episode.Landscape ?? Episode.Backdrop
    public double? Progress { get; }       // Labels.Progress(Episode)
    public bool HasProgress { get; }       // Progress is not null
    public bool Played { get; }            // Episode.Played
}

public static class EpisodeMenuBuilder
{
    public static IReadOnlyList<SeasonGroup> Build(IReadOnlyList<MediaItem> episodes, string currentId);
}
```

(Named `EpisodeMenuBuilder`, not `EpisodeMenu`, so it doesn't collide with `PlayerViewModel.EpisodeMenu`.)

- [ ] **Step 1: Write the builder tests**

```csharp
[Fact] public void GroupsOrderedWithSpecialsAndOther()
// episodes in seasons 2, 0, 1, null → titles ["Specials", "Season 1", "Season 2", "Other"] (today's order).

[Fact] public void OnlyCurrentSeasonExpanded()
// current is S2E1 → IsExpanded: Season 1 false, Season 2 true.

[Fact] public void CurrentSpecialExpandsSpecials()
// current is S0E1 → only "Specials" expanded.

[Fact] public void EntryCarriesCodeNameOverviewImageAndState()
// S2E5 "The Trial", Overview "x", Landscape L, Played true, ResumePosition half → Code "S2 E5", HasCode, Name,
// HasOverview, Image == L, Played, HasProgress; IsCurrent only on the current id.

[Fact] public void EntryWithoutNumbersOrOverview()
// SeasonNumber null, EpisodeNumber null, Overview null, Landscape null, Backdrop B → Code null, HasCode false,
// HasOverview false, Image == B.

[Fact] public void EpisodesOrderedByNumberUnnumberedLast()
```

Update `EpisodeMenuGroupsBySeasonAndMarksCurrent`: assert `Code` (`["S1 E1", "S1 E2"]`) and `Name` instead of `Label`, plus `IsExpanded` (`[true, false]`).

- [ ] **Step 2: Run, expect compile failure**

Run: `dotnet test tests/Matinee.App.Tests --filter "FullyQualifiedName~EpisodeMenuBuilderTests|FullyQualifiedName~PlayerViewModelTests"`
Expected: build error, `EpisodeMenuBuilder` not found.

- [ ] **Step 3: Implement `EpisodeMenu.cs`**, move the grouping/ordering logic out of `PlayerViewModel.BuildEpisodeMenu` into `EpisodeMenuBuilder.Build` unchanged, add `isExpanded: group contains currentId`. `PlayerViewModel` calls `EpisodeMenuBuilder.Build(...)` in the same place (the `_menuBuiltFrom` reference check stays). Delete the old records from `SeekMark.cs`.

- [ ] **Step 4: Run, expect pass**

Run: `dotnet test tests/Matinee.App.Tests`
Expected: all pass (the view still binds `Label` until Task 3: if the XAML compile fails on `Label`, change that one binding to `Name` here and leave the rest for Task 3).

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.App/Features/Player tests/Matinee.App.Tests
git commit -m "feat(player): episode menu models carry code, overview, image and watched state"
```

---

### Task 3: Flyout template, scroll to current, manual check

**Files:**
- Modify: `src/Matinee.App/Features/Player/PlayerOverlayView.axaml` (styles ~L32–41, flyout ~L100–122)
- Modify: `src/Matinee.App/Features/Player/PlayerOverlayView.axaml.cs` (flyout `Opened` handler, new `ScrollToCurrentEpisode()`)
- Create (only if anything is left open): `docs/superpowers/notes/2026-11-21-episode-menu-deferred.md`

**Interfaces:**
- Consumes: `SeasonGroup`, `EpisodeEntry` from Task 2; `img:RemoteImage.Source/DecodeWidth`, `fmt:IconConverter`, `Border.nowViewing`, `Border.badge.watched`, `ProgressBar.thin`, `Path.icon` (see `src/Matinee.App/Features/Cards/EpisodeRowCard.axaml` and `CardBadges.axaml`).

- [ ] **Step 1: Template**

- Flyout `ScrollViewer` (give it `x:Name="EpisodesScroll"`) `Width` ≈460.
- Season: `Expander` with `Header="{Binding Title}"`, `IsExpanded="{Binding IsExpanded, Mode=TwoWay}"`, styled under a `Expander.season` class for the dark overlay: transparent background and border, caption-weight header, stretch width. Content: the episodes `ItemsControl`.
- Row (`Button.episode`, `Click="OnEpisodeClick"` as today): `Grid ColumnDefinitions="Auto,*"`, column spacing ≈12.
  - Left: `Border Classes="card"` 120×68 with the placeholder `Path` (episode icon), `Image Classes="remote"` (`DecodeWidth` 240), the watched badge (top-right, visible on `Played`), the `nowViewing` border with `TextBlock Text="Now playing"` (visible on `IsCurrent`), and `ProgressBar Classes="thin"` at the bottom (visible on `HasProgress`).
  - Right `StackPanel` (spacing 2, top-aligned): caption `Code` (visible on `HasCode`), `Name` (1 line, ellipsis), caption `Overview` (`TextWrapping="Wrap" MaxLines="2" TextTrimming="CharacterEllipsis"`, visible on `HasOverview`).
- `Button.episode.current`: accent tint background (low-alpha `AccentBrush`), not the accent foreground used today.

- [ ] **Step 2: Scroll to current**

In the constructor's flyout loop, for `EpisodesFlyout.Opened` also call `ScrollToCurrentEpisode()`, posted with `Dispatcher.UIThread.Post(..., DispatcherPriority.Loaded)` so the rows are laid out. It finds the first `Button` under `EpisodesScroll` (`GetVisualDescendants()`) whose `DataContext` is `EpisodeEntry { IsCurrent: true }` and calls `BringIntoView` with a rect inflated ≈24 above, so the row isn't flush against the top edge. No current row → do nothing.

- [ ] **Step 3: Build and run the full test suites**

Run: `dotnet build Matinee.slnx` then `dotnet test Matinee.slnx`
Expected: build clean (no new warnings), all tests pass.

- [ ] **Step 4: Check it in the running app** (use the `run` skill)

Play an episode from season ≥2 of a show with several seasons and specials, open Episodes, and confirm:
- only the current season is expanded; others expand and collapse on click;
- the current row is in view on open, with "Now playing" and the tint;
- rows show thumbnail, "S2 E5", name, 2-line overview ending in "…"; a long name ellipsizes;
- the watched check and progress bars match the season page;
- clicking another episode plays it; reopening shows the previous one now marked watched (if finished) and the new one current.

Anything you couldn't check (e.g. no server with specials) goes in the deferred note as a manual check for the owner.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.App/Features/Player docs/superpowers/notes
git commit -m "feat(player): collapsible seasons and rich rows in the episode menu"
```

Per `CLAUDE.md`: any unfixed review findings, manual checks still waiting on the owner, or follow-ups go in
`docs/superpowers/notes/2026-11-21-episode-menu-deferred.md` (status line at the top, `file:line`, user impact, fix
idea) and are committed before the work is reported done.
