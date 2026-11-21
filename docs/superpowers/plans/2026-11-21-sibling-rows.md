# Sibling Rows Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Season pages get a row of the show's seasons and episode pages a row of the season's episodes, each opened
scrolled so the current item is first; all horizontal card rows (Home included) share one row control with arrows.

**Architecture:** A pure `RowScroll` class holds the offset math (focus offset, arrow targets, arrow visibility). A
`CardRow` user control wraps a horizontal virtualized `ItemsControl` in a `ScrollViewer`, applies the focus offset after
each load, and drives two arrow buttons from `RowScroll`. View models expose sibling card collections plus the current
item's index; cards carry `IsCurrent` for the "Now viewing" badge.

**Tech Stack:** .NET 10, Avalonia 12.1.6 (Fluent, compiled bindings), CommunityToolkit.Mvvm, xUnit +
Avalonia.Headless.XUnit (`[AvaloniaFact]`).

**Spec:** `docs/superpowers/specs/2026-11-21-sibling-rows-design.md`

## Global Constraints

- Episode card title format: `Labels.CodeAndName` ("S2 E5 · The Trial"). Description: `TextBlock.caption`, wrap,
  `MaxLines="3"`, `TextTrimming="CharacterEllipsis"`.
- Badge copy: exactly `Now viewing`. Episode count copy: `1 episode` / `N episodes` (also `0 episodes`).
- Card widths: poster 150, landscape/episode-row 320. Row spacing 16. Step = width + 16.
- A row with fewer than 2 items is hidden. A failed sibling fetch hides the row; no page error, no notice.
- Arrows: never skip a card; always land with a card start at the left edge (spec, "Arrows").
- Order of every list is unchanged; only the starting scroll offset moves.
- Every `ScrollViewer` already gets the thin bar globally (`Theme/Controls.axaml`); do not restyle scroll bars.
- Run tests: `dotnet test tests/Matinee.App.Tests --filter "FullyQualifiedName~<Class>"` (and the Jellyfin/Core
  projects likewise). Full suite: `dotnet test Matinee.slnx`.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **Current item near the end of the row** — the row scrolls to its end, the item is fully visible (Task 3 test
   `FocusNearEndClampsToEnd`).
2. **Arrow click while the offset sits between card edges** (after a touch pan or bar drag) — snaps to a card start,
   no card skipped (Task 2 tests `ForwardFromMidCard…`, `BackFromMidCard…`).
3. **Window narrower than one card** — arrows still move one card each way and never stall (Task 2 test
   `NarrowViewportStillAdvances`).
4. **Page reload after playback** (collection cleared and refilled) and items arriving before the first layout — focus
   re-applies (Task 3 test `ReloadReappliesFocus`).
5. **Episode/season data gaps** — current item missing from the fetched list (no badge, start at 0), episode without
   `SeasonId` (match by number), sibling fetch throwing (row hidden, page fine) (Tasks 6 and 7 tests).

---

### Task 1: Episode overview through the data layer

**Files:**
- Modify: `src/Matinee.Core/Models/MediaItem.cs` (add parameter)
- Modify: `src/Matinee.Jellyfin/Mapping/ItemMapper.cs` (`ToItem`)
- Modify: `src/Matinee.Jellyfin/JellyfinServer.cs:55-56` (`GetEpisodesAsync`)
- Modify: `tests/Matinee.Jellyfin.Tests/Fixtures/episodes.json` (an `"Overview"` on the first episode)
- Test: `tests/Matinee.Jellyfin.Tests/JellyfinServerBrowsingTests.cs`

**Interfaces:**
- Produces: `MediaItem.Overview` (`string?`, last optional parameter, default `null`).

- [ ] **Step 1: Update the tests**

In `EpisodesMapSeasonsIncludingSpecials`, change the expected query to
`"?userId=user-1&fields=UserData,Overview&isMissing=false&enableImageTypes=Primary,Backdrop,Thumb&imageTypeLimit=1"`
and add `Assert.Equal("<the overview you put in the fixture>", items[0].Overview);` and
`Assert.Null(items[1].Overview);` (leave the second fixture episode without one).

- [ ] **Step 2: Run, expect FAIL** — `dotnet test tests/Matinee.Jellyfin.Tests --filter "FullyQualifiedName~EpisodesMapSeasons"`; fails on query and on `Overview` not existing (compile error).

- [ ] **Step 3: Implement** — add `string? Overview = null` after `SeasonName` in `MediaItem`; pass `dto.Overview`
  in `ItemMapper.ToItem` (for all kinds); `GetEpisodesAsync` uses `fields=UserData,Overview`.

- [ ] **Step 4: Run, expect PASS** — same command, then `dotnet build Matinee.slnx` (no other call sites break; the
  parameter is optional).

- [ ] **Step 5: Commit** — `feat(jellyfin): episodes carry their overview`

---

### Task 2: `RowScroll` — offset math

**Files:**
- Create: `src/Matinee.App/Features/Cards/RowScroll.cs`
- Test: `tests/Matinee.App.Tests/RowScrollTests.cs`

**Interfaces:**
- Produces (all `public static`, in `Matinee.App.Features.Cards.RowScroll`; card `i` spans
  `[i*step, i*step + itemWidth]`, `step = itemWidth + spacing`; `extent` is the scrollable content width;
  results are clamped to `[0, max(0, extent - viewport)]`):
  - `double FocusOffset(int index, double itemWidth, double spacing, double viewport, double extent)`
  - `double Forward(double offset, double viewport, double extent, double itemWidth, double spacing)`
  - `double Back(double offset, double viewport, double extent, double itemWidth, double spacing)`
  - `bool CanGoBack(double offset)` — `offset > 0.5`
  - `bool CanGoForward(double offset, double viewport, double extent)` — `offset + viewport < extent - 0.5`

- [ ] **Step 1: Write the failing tests** (width 320, spacing 16 → step 336; 20 cards → extent `20*336`; viewport 1000
  unless stated)

```csharp
[Fact] public void FocusOffsetPutsCardAtLeftEdge() => Assert.Equal(5 * 336, RowScroll.FocusOffset(5, 320, 16, 1000, 20 * 336));
[Fact] public void FocusOffsetClampsAtEnd() => Assert.Equal(20 * 336 - 1000, RowScroll.FocusOffset(19, 320, 16, 1000, 20 * 336));
[Fact] public void FocusOffsetWhenAllFit() => Assert.Equal(0, RowScroll.FocusOffset(2, 320, 16, 2000, 3 * 336));
// At offset 0, viewport 1000: cards 0,1 full (0..656), card 2 cut (672..992 fits? 992 <= 1000 → full), card 3 cut.
[Fact] public void ForwardFromEdgeStartsAtFirstCutCard() => Assert.Equal(3 * 336, RowScroll.Forward(0, 1000, 20 * 336, 320, 16));
// Mid-card: offset 500 → visible 500..1500; card 4 (1344..1664) is the first not fully visible.
[Fact] public void ForwardFromMidCardSnapsToCardStart() => Assert.Equal(4 * 336, RowScroll.Forward(500, 1000, 20 * 336, 320, 16));
// Back from 4*336=1344: last card starting before 1344 is card 3 (1008..1328); smallest start keeping it in view:
// ceil((1328-1000)/336)=1 → 336.
[Fact] public void BackShowsLastHiddenCardFully() => Assert.Equal(336, RowScroll.Back(4 * 336, 1000, 20 * 336, 320, 16));
// Back from 500: card 1 (336..656) starts before 500 → ceil((656-1000)/336) <= 0 → 0.
[Fact] public void BackFromMidCardSnapsToCardStart() => Assert.Equal(0, RowScroll.Back(500, 1000, 20 * 336, 320, 16));
[Fact] public void ForwardClampsAtEnd() => Assert.Equal(20 * 336 - 1000, RowScroll.Forward(17 * 336, 1000, 20 * 336, 320, 16));
[Fact] public void NarrowViewportStillAdvances()
{
    Assert.Equal(336, RowScroll.Forward(0, 200, 20 * 336, 320, 16));      // card wider than viewport: next card
    Assert.Equal(336, RowScroll.Back(2 * 336, 200, 20 * 336, 320, 16));  // previous card, not stuck
}
[Fact] public void ArrowVisibility()
{
    Assert.False(RowScroll.CanGoBack(0));
    Assert.True(RowScroll.CanGoBack(10));
    Assert.True(RowScroll.CanGoForward(0, 1000, 20 * 336));
    Assert.False(RowScroll.CanGoForward(20 * 336 - 1000, 1000, 20 * 336));
    Assert.False(RowScroll.CanGoForward(0, 2000, 3 * 336));
}
```

- [ ] **Step 2: Run, expect FAIL** — `dotnet test tests/Matinee.App.Tests --filter "FullyQualifiedName~RowScrollTests"` (type missing).

- [ ] **Step 3: Implement `RowScroll`**

```text
Forward: i = smallest card index with i*step + itemWidth > offset + viewport + 0.5
         target = i*step; if target <= offset + 0.5: target = (floor(offset/step) + 1) * step
Back:    if offset <= 0.5 → 0
         k = ceil(offset/step - 0.5/step) - 1     // last card whose start is before offset
         j = min(k, max(0, ceil((k*step + itemWidth - viewport) / step)))   // min: card wider than viewport
         target = j*step                          // j <= k, so target < offset
Both clamp to [0, max(0, extent - viewport)].
```

- [ ] **Step 4: Run, expect PASS** — same command.

- [ ] **Step 5: Commit** — `feat(cards): row scroll math for focus offset and arrows`

---

### Task 3: `CardRow` control

**Files:**
- Create: `src/Matinee.App/Features/Cards/CardRow.axaml`, `CardRow.axaml.cs`
- Modify: `src/Matinee.App/Theme/Icons.axaml` (add `IconForward` = `M9,5 L16,12 L9,19`; back arrow reuses `IconBack`)
- Modify: `src/Matinee.App/Theme/Controls.axaml` (`Button.rowArrow` style; fix the stale comment above
  `ItemsControl.row` — the bar no longer widens)
- Test: `tests/Matinee.App.Tests/CardRowTests.cs`

**Interfaces:**
- Consumes: `RowScroll` (Task 2).
- Produces: `Matinee.App.Features.Cards.CardRow : UserControl` with styled properties
  `IEnumerable? ItemsSource`, `IDataTemplate? ItemTemplate`, `double ItemWidth`, `double ImageHeight` (to centre the
  arrows on the card images), `int? FocusIndex`. Named parts `Scroller` (ScrollViewer), `BackArrow`, `ForwardArrow`
  (Buttons). Constant `CardRow.Spacing = 16`.

Layout: `Grid` → `ScrollViewer x:Name="Scroller"` (horizontal Auto, vertical Disabled) → `ItemsControl.row` with
`<VirtualizingStackPanel Orientation="Horizontal" />`; each container gets right margin 16 (a style on the
`ItemsControl`'s `ContentPresenter` children), so extent = `count × step` and card starts are exact multiples of
`step`. Arrows: 40-DIP round buttons, `IsVisible` from `RowScroll.CanGoBack/CanGoForward` (updated on
`ScrollChanged`), `Opacity` 0 → 1 under `CardRow:pointerover` with a short transition, top margin
`4 + ImageHeight/2 - 20`. Click sets `Scroller.Offset` to `RowScroll.Forward/Back`.

Focus: whenever `ItemsSource` changes, its collection raises `CollectionChanged`, or `FocusIndex` changes, mark focus
pending. Apply it (`Scroller.Offset = new(RowScroll.FocusOffset(...), 0)`) on the first layout pass where
`Scroller.Extent.Width > 0`, then clear the flag. `FocusIndex` null → nothing applied (row starts at 0).

Touch: keep the Fluent `ScrollViewer` template's `ScrollGestureRecognizer`; ensure on `Scroller`
`IsScrollChainingEnabled="True"` (default — set explicitly) and `IsScrollInertiaEnabled="True"`.

- [ ] **Step 1: Write failing headless tests** — host a `CardRow` with `ItemWidth=320`, 30 plain `Border`s of width
  320 via a `FuncDataTemplate`, in a `Window` 1200×600, then `Dispatcher.UIThread.RunJobs()`:
  - `FocusPutsItemFirst`: `FocusIndex=10` → `Scroller.Offset.X == 10*336`.
  - `FocusNearEndClampsToEnd`: `FocusIndex=29` → `Offset.X == Extent.Width - Viewport.Width`.
  - `NoFocusStartsAtBeginning`: `FocusIndex=null` → `Offset.X == 0`, `BackArrow.IsVisible == false`,
    `ForwardArrow.IsVisible == true`.
  - `ReloadReappliesFocus`: bind an `ObservableCollection`, focus 10, set `Scroller.Offset` to 0 (user scrolled),
    `Clear()` and re-add 30 items → `Offset.X == 10*336`.
  - `ForwardArrowSnapsToNextCard`: offset 0, click `ForwardArrow` (`Command`/`RaiseEvent(ClickEvent)`) →
    `Offset.X == RowScroll.Forward(0, Viewport, Extent, 320, 16)`.
  - `OnlyVisibleCardsAreCreated`: 500 items → realized containers (`ItemsControl.GetRealizedContainers()`) fewer than 20.
  - `TouchPanningIsEnabled`: the `ScrollContentPresenter` in `Scroller` has a `ScrollGestureRecognizer` with
    `CanHorizontallyScroll == true`, and `Scroller.IsScrollChainingEnabled == true`.

- [ ] **Step 2: Run, expect FAIL** — `dotnet test tests/Matinee.App.Tests --filter "FullyQualifiedName~CardRowTests"`.

- [ ] **Step 3: Implement `CardRow`, icon and styles** as described above.

- [ ] **Step 4: Run, expect PASS** — same command.

- [ ] **Step 5: Commit** — `feat(cards): shared CardRow with focus offset and scroll arrows`

---

### Task 4: Home rows onto `CardRow`

**Files:**
- Modify: `src/Matinee.App/Features/Home/HomeView.axaml` (the three `ScrollViewer.cardRow` blocks)
- Test: existing Home tests (`HomeViewModelTests`, `LayoutBehaviourTests`, `StartupTests`)

**Interfaces:**
- Consumes: `CardRow` (Task 3).

- [ ] **Step 1: Replace each `ScrollViewer.cardRow` + `ItemsControl.row` pair** with
  `<cards:CardRow ItemsSource="{Binding …}" ItemWidth="320" ImageHeight="180">` (Next Up, Continue Watching, landscape)
  and `ItemWidth="150" ImageHeight="225"` (Recently Added, poster), each keeping its `DataTemplate` as
  `CardRow.ItemTemplate`. No `FocusIndex`. Remove the now-unused `cardRow` class.

- [ ] **Step 2: Run** — `dotnet test tests/Matinee.App.Tests`. Expected: all PASS. Any test that looked for
  `ScrollViewer.cardRow` is updated to find `CardRow`.

- [ ] **Step 3: Commit** — `refactor(home): Home rows use CardRow`

---

### Task 5: Card pieces — `IsCurrent`, episode count, badge, episode row card

**Files:**
- Modify: `src/Matinee.App/Features/Cards/MediaCardViewModel.cs`
- Modify: `src/Matinee.App/Formatting/Labels.cs`
- Modify: `src/Matinee.App/Features/Cards/PosterCard.axaml` (badge)
- Create: `src/Matinee.App/Features/Cards/EpisodeRowCard.axaml`, `.axaml.cs`
- Modify: `src/Matinee.App/Theme/Controls.axaml` (`Border.nowViewing` style)
- Test: `tests/Matinee.App.Tests/MediaCardViewModelTests.cs`, `tests/Matinee.App.Tests/LabelsTests.cs`

**Interfaces:**
- Produces:
  - `MediaCardViewModel(..., string? title = null, bool isCurrent = false)` and `bool IsCurrent { get; }`.
  - `Labels.EpisodeCount(int count) -> string` ("1 episode", "N episodes").
  - `EpisodeRowCard` (320 wide, `x:DataType=MediaCardViewModel`): `LandscapeCard`'s image, `CardBadges`, play
    overlay, progress bar and context menu; below, `Title` (one line, ellipsis) and `Item.Overview` (caption, wrap,
    `MaxLines=3`, ellipsis, hidden when empty).
  - `Border.nowViewing` with a `TextBlock` "Now viewing": top-left of the image, margin 6, accent background,
    `OnAccentBrush` text, font 11, padding `6,2`, corner radius 4; `IsVisible="{Binding IsCurrent}"`. Placed in
    `PosterCard` and `EpisodeRowCard` image grids.

- [ ] **Step 1: Failing tests** — `EpisodeCountWords`: `Labels.EpisodeCount(0) == "0 episodes"`, `(1) == "1 episode"`,
  `(12) == "12 episodes"`. `CardKnowsItIsCurrent`: a card built with `isCurrent: true` has `IsCurrent`; default false.

- [ ] **Step 2: Run, expect FAIL** — `--filter "FullyQualifiedName~LabelsTests|FullyQualifiedName~MediaCardViewModelTests"`.

- [ ] **Step 3: Implement** the label, the property, the badge style, the badge in `PosterCard`, and `EpisodeRowCard`.

- [ ] **Step 4: Run, expect PASS**, then `dotnet build Matinee.slnx`.

- [ ] **Step 5: Commit** — `feat(cards): Now viewing badge, episode count label, episode row card`

---

### Task 6: Seasons row on the season page

**Files:**
- Modify: `src/Matinee.App/Features/Series/SeasonViewModel.cs`, `SeasonView.axaml`
- Modify: `src/Matinee.App/Features/Series/SeriesViewModel.cs` (pass loaded seasons)
- Create: `src/Matinee.App/Features/Series/SeasonEpisodes.cs`
- Test: `tests/Matinee.App.Tests/SeriesViewModelTests.cs` (season tests live here)

**Interfaces:**
- Consumes: `MediaCardViewModel(isCurrent:)`, `Labels.EpisodeCount` (Task 5), `CardRow` (Task 3).
- Produces:
  - `SeasonEpisodes.Order(IEnumerable<MediaItem> episodes) -> List<MediaItem>`: by episode number, unnumbered last
    (the order `SeasonViewModel.LoadAsync` uses today; switch it to this).
  - `SeasonViewModel(MediaItem season, ShellContext context, ShellViewModel shell, Func<CancellationToken, Task<IReadOnlyList<MediaItem>>> seriesEpisodes, MediaItem? series = null, Func<CancellationToken, Task<IReadOnlyList<MediaItem>>>? seriesSeasons = null)`;
    `seriesSeasons` null → `Server.GetSeasonsAsync(Season.SeriesId)` when `SeriesId` is set, else no row.
  - `SeasonViewModel : ICardActions` for its season cards: `Open` of a season pushes
    `new SeasonViewModel(item, Context, shell, seriesEpisodes, series, seriesSeasons)`; everything else delegates to
    `shell`.
  - `ObservableCollection<MediaCardViewModel> SiblingSeasons`, `[ObservableProperty] int? CurrentSeasonIndex`,
    `[ObservableProperty] bool HasSiblingSeasons` (≥ 2 cards). `Cards` override returns `Episodes` and `SiblingSeasons`.
  - `SeriesViewModel` keeps its loaded seasons list and passes `_ => Task.FromResult(list)`.

Load order: episodes as today (their failure still errors the page), then seasons inside a `try`; any exception other
than cancellation of `ct` leaves `SiblingSeasons` empty and `HasSiblingSeasons` false. Season card subtitle:
`Labels.EpisodeCount(episodes.Count(e => e.SeasonNumber == season.SeasonNumber))` over **all** the show's episodes.
Current season matched by `Id`.

View: under the title/buttons block, above the episode grid: a `StackPanel` (visible on `HasSiblingSeasons`) with
`TextBlock.title` "Seasons" and `CardRow ItemWidth="150" ImageHeight="225" FocusIndex="{Binding CurrentSeasonIndex}"`
using `PosterCard`; the row gets `Margin="0,0,-40,0"` so it runs to the window edge like Home's rows.

- [ ] **Step 1: Failing tests**
  - `SeasonPageListsSiblingSeasonsWithCounts`: seasons 1–3, episodes 2 in S1 and 3 in S2 → open season 2 from the
    series page; `SiblingSeasons` titles `["Season 1","Season 2","Season 3"]`, subtitles
    `["2 episodes","3 episodes","0 episodes"]`, `CurrentSeasonIndex == 1`, only card 1 `IsCurrent`,
    `HasSiblingSeasons`, and `GetSeasonsAsync` called once in total (`_f.Server.Calls`).
  - `SiblingSeasonOpensWithCachedEpisodes`: from that season page, `SiblingSeasons[2].OpenCommand` → new
    `SeasonViewModel` for season 3 on top; `GetEpisodesAsync` still called once.
  - `SingleSeasonHidesRow`: one season → `HasSiblingSeasons == false`.
  - `SeasonsFetchFailureHidesRowOnly`: page opened via `_shell.Open(Season(1))`, `Throws["GetSeasonsAsync"]` set →
    `ErrorMessage` null, episodes loaded, `HasSiblingSeasons == false`.
  - `CurrentSeasonMissingFromList`: list without the page's season → `CurrentSeasonIndex == null`, no card current.

- [ ] **Step 2: Run, expect FAIL** — `--filter "FullyQualifiedName~SeriesViewModelTests"`.

- [ ] **Step 3: Implement** as above.

- [ ] **Step 4: Run, expect PASS** (all `SeriesViewModelTests`, including the existing ones).

- [ ] **Step 5: Commit** — `feat(series): seasons row on the season page`

---

### Task 7: Episodes row on the episode page

**Files:**
- Modify: `src/Matinee.App/Features/Details/DetailsViewModel.cs`, `DetailsView.axaml`
- Test: `tests/Matinee.App.Tests/DetailsViewModelTests.cs`, `tests/Matinee.App.Tests/DetailsViewTests.cs`

**Interfaces:**
- Consumes: `SeasonEpisodes.Order` (Task 6), `MediaCardViewModel(isCurrent:)`, `EpisodeRowCard` (Task 5), `CardRow`
  (Task 3).
- Produces: `ObservableCollection<MediaCardViewModel> SeasonEpisodes`, `[ObservableProperty] int? CurrentEpisodeIndex`,
  `[ObservableProperty] bool HasSeasonEpisodes` (≥ 2), `string SeasonRowTitle => SeasonLabel ?? "Episodes"`,
  `internal Task? PendingSiblings` (tests await it, like `PendingPartOf`). `Cards` override returns `SeasonEpisodes`.

After details load, for an episode with `SeriesId` and a non-null `_actions`: `PendingSiblings` = fetch
`Server.GetEpisodesAsync(SeriesId)`, keep episodes in the same season (by `SeasonId` when both have one, else by
`SeasonNumber`), `SeasonEpisodes.Order`, cards built with `title: Labels.CodeAndName(e)`, `CardShape.Landscape`,
actions `_actions`, `isCurrent: e.Id == Item.Id`. Failure (not `ct` cancellation) → empty, hidden. Cleared at the start
of every load.

View: after the `MaxWidth="900"` StackPanel, inside the outer StackPanel, a `StackPanel Margin="40,0,0,40"` (visible on
`HasSeasonEpisodes`) with `TextBlock.title` bound to `SeasonRowTitle` and
`CardRow ItemWidth="320" ImageHeight="180" FocusIndex="{Binding CurrentEpisodeIndex}"` using `EpisodeRowCard`.

- [ ] **Step 1: Failing tests** (view-model tests construct `new DetailsViewModel(item, _f.Context, actions, shell)` and
  await `PendingSiblings`)
  - `EpisodePageListsItsSeasonInOrder`: show episodes S1E1, S2E2, S2E1, S2(no number), S3E1; page for S2E2 with
    `SeasonId="season-2"` on the S2 ones → titles `["S2 E1 · …","S2 E2 · …", "<unnumbered name>"]`,
    `CurrentEpisodeIndex == 1`, only that card current, `SeasonRowTitle` equals the page's `SeasonLabel`.
  - `EpisodesWithoutSeasonIdMatchByNumber`: no `SeasonId` anywhere → same filtering by `SeasonNumber`.
  - `EpisodesFetchFailureHidesRowOnly`: `Throws["GetEpisodesAsync"]` → `ErrorMessage` null, `CanPlay` as usual,
    `HasSeasonEpisodes == false`.
  - `MoviesHaveNoEpisodeRow`: a movie → `GetEpisodesAsync` not in `Calls`, `PendingSiblings` null.
  - View test `EpisodeRowStartsAtCurrentEpisode` (`[AvaloniaFact]`, window 1200×900): 30 episodes, current is #12 →
    the `CardRow`'s `Scroller.Offset.X == 12 * 336` (or clamped end).

- [ ] **Step 2: Run, expect FAIL** — `--filter "FullyQualifiedName~DetailsViewModelTests|FullyQualifiedName~DetailsViewTests"`.

- [ ] **Step 3: Implement** as above.

- [ ] **Step 4: Run, expect PASS**, then the full suite `dotnet test Matinee.slnx`.

- [ ] **Step 5: Commit** — `feat(details): episodes row on the episode page`

---

### Task 8: Deferred note and final check

**Files:**
- Create: `docs/superpowers/notes/2026-11-21-sibling-rows-deferred.md`

- [ ] **Step 1: Write the note** (status line at top; per item: what, where `file:line`, what the user would notice,
  fix idea). It must hold at least the owner's manual checks from the spec: touch panning / vertical swipe through a
  row / tap opens a card; long season (100+ episodes) focus in the middle and near the end; arrows appear on hover and
  hide at the ends. Add every review finding left unfixed.

- [ ] **Step 2: Run** `dotnet test Matinee.slnx` — expected: all PASS.

- [ ] **Step 3: Commit** — `docs: sibling rows deferred note`
