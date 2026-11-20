# QoL Follow-ups Implementation Plan (plan 10)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the five things the owner hit on first use of the QoL pass and close all eleven minors its final review
deferred, so both notes end with nothing open.

**Architecture:** Each fix goes in the file that owns the behaviour, with a test that fails first. Two small seams are
new: a load generation counter in `PageViewModel` (the spinner) and an `OnPageClosed` hook in `ServerPageViewModel`
(sealed unsubscription). One new shell command, `ReloadAllCommand`, backs the refresh button and F5.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6, CommunityToolkit.Mvvm 8.4.2, libmpv (pinned), xUnit (v2 for
Core/Jellyfin/Mpv, v3 + `Avalonia.Headless.XUnit` for App).

**Spec:** `docs/superpowers/specs/2026-11-20-qol-followups-design.md`. The two source notes:
`docs/superpowers/notes/2026-11-20-qol-feedback.md`, `docs/superpowers/notes/2026-11-20-qol-deferred-minors.md`.

**One change from the spec:** minor 7 is closed by the refresh only, not also by an item page's Retry. Retry is what
`ShellViewModel.Refresh()` runs after every video, so tying the index to it would rebuild every collection's member
list after each episode.

## Global Constraints

- `TreatWarningsAsErrors` stays on, and the build has 0 warnings.
- Projects under `src/` other than the App stay `IsAotCompatible`.
- Every fix gets a test that fails first, except where a task says why it can't (Task 13, minor 5).
- Every existing test keeps passing. Where a task changes an existing test, it names it.
- Windows CI only where needed (no new Windows-only jobs).
- Branch `fix/qol-followups`, one commit per task, each message ending with
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Code reaches `main` only through a PR.
- Full check after each task: `dotnet build Matinee.slnx -c Release` and `dotnet test Matinee.slnx -c Release --no-build`.

## Review Focus

1. **Refresh keeps the user's place.** Pressing F5 on a sorted, filtered library three pages deep must keep the page,
   its sort/filter and the back stack, and keep the selected rail entry highlighted. Task 11 tests the back stack and
   the selection.
2. **Refresh while the server is down.** The rail must keep its current libraries (not empty out) and the page shows
   its usual "Can't reach …" error. Task 11 tests a failed library fetch.
3. **Sort/filter survives a quick close.** With queued saves, changing the sort and closing the window at once must
   still have the new sort on the next launch. Task 2 tests a save queued just before `SaveWindow`.
4. **Episode with no season ID** (older servers, specials, odd metadata): the Season link is hidden, not broken, and
   the show link still works. Task 10 tests an episode with `SeasonId = null`.
5. **Badge row on a card that's both favorite and watched** at the same time as a progress bar: badges stay top-right,
   in order heart then check, and never overlap the progress bar. Task 7 checks the order in the template test.

---

### Task 1: Opaque preview frames (feedback 3)

**Files:**
- Modify: `src/Matinee.App/Playback/FrameImages.cs`
- Test: `tests/Matinee.App.Tests/FrameImagesTests.cs` (new)

**Interfaces:**
- Produces: `FrameImages.ToBitmap(VideoFrame)` unchanged in signature; its pixels always have alpha 255.

- [ ] **Step 1: Write the failing test**

```csharp
[AvaloniaFact]
public void BitmapIsOpaqueWhenTheFrameHasZeroAlpha()
{
    // 2×1 frame, bgr0: fourth byte 0, padded stride 12.
    var frame = new VideoFrame(TimeSpan.Zero, 2, 1, 12, [10, 20, 30, 0, 40, 50, 60, 0, 9, 9, 9, 9]);

    var bitmap = (WriteableBitmap)FrameImages.ToBitmap(frame)!;

    using var locked = bitmap.Lock();
    var pixels = new byte[8];
    Marshal.Copy(locked.Address, pixels, 0, 8);
    Assert.Equal([10, 20, 30, 255, 40, 50, 60, 255], pixels);
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test tests/Matinee.App.Tests -c Release --filter BitmapIsOpaqueWhenTheFrameHasZeroAlpha`
Expected: FAIL (alpha bytes are 0).

- [ ] **Step 3: Implement.** After copying each row, set every fourth byte of the destination row to 255. Do this in
  the copy loop, without an extra full-frame buffer. Both preview paths (the hidden mpv's `bgr0` and the server
  tiles' `Crop`) go through this method, so this one fix covers both.

- [ ] **Step 4: Run the test (PASS), then the full check.**

- [ ] **Step 5: Commit** `fix(player): seek-bar previews are opaque`

---

### Task 2: `ui-state.json` tolerates nulls; sort/filter saves leave the UI thread (minors 3, 4)

**Files:**
- Modify: `src/Matinee.Core/Settings/UiState.cs`
- Test: `tests/Matinee.Core.Tests/UiStateStoreTests.cs`

**Interfaces:**
- Produces:
  - `public Task SaveQuery(string key, LibraryQuery query)` (was `void`). It records the query in memory at once,
    so `QueryFor` and `Load` return it immediately, and writes the file on a background queue. Writes run one at a
    time, in call order. The returned task completes when this write has finished, and it never faults.
  - `SaveWindow` first waits up to 2 s for queued writes, then writes synchronously (it runs while the window
    closes).
  - Existing callers that ignore the returned task (`LibraryViewModel.QueryChanged`) compile unchanged.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public void NullQueryEntryIsSkipped()
{
    Directory.CreateDirectory(_dir);
    File.WriteAllText(FilePath, """{"Queries":{"x":null,"y":{"Sort":"Rating","Descending":true}}}""");
    var store = new UiStateStore(_dir);

    Assert.Equal(LibraryQuery.Default, store.QueryFor("x"));
    Assert.Equal(LibrarySort.Rating, store.QueryFor("y").Sort);
    Assert.Single(store.Load().Queries);
}

[Fact]
public async Task QueuedSaveIsVisibleAtOnceAndOnDisk()
{
    var store = new UiStateStore(_dir);
    var saved = store.SaveQuery("lib-1", Query);

    Assert.Equal(Query, store.QueryFor("lib-1"));
    await saved;
    Assert.Equal(Query, new UiStateStore(_dir).QueryFor("lib-1"));
}

[Fact]
public async Task LastOfManyQueuedSavesWins()
{
    var store = new UiStateStore(_dir);
    Task last = Task.CompletedTask;
    foreach (var sort in Enum.GetValues<LibrarySort>()) last = store.SaveQuery("lib-1", Query with { Sort = sort });
    await last;

    Assert.Equal(Enum.GetValues<LibrarySort>()[^1], new UiStateStore(_dir).QueryFor("lib-1").Sort);
}

[Fact]
public void SaveWindowRightAfterAQueuedSaveKeepsBoth()
{
    var store = new UiStateStore(_dir);
    _ = store.SaveQuery("lib-1", Query);
    store.SaveWindow(Placement);

    var reread = new UiStateStore(_dir).Load();
    Assert.Equal(Placement, reread.Window);
    Assert.Equal(Query, reread.Queries["lib-1"]);
}
```

- [ ] **Step 2: Run them to verify they fail.** `NullQueryEntryIsSkipped` throws, and the others fail to compile
  (`SaveQuery` returns `void`).

- [ ] **Step 3: Implement.**
  - `ToState` skips entries whose value is null.
  - Keep the pending queries in a dictionary under `_gate`. `Load` and `QueryFor` overlay them on what's on disk.
  - Chain each write onto a `Task _tail` with `ContinueWith(..., TaskScheduler.Default)`. Every step goes through the
    existing `Update`, which already swallows IO errors.
  - A write removes its key from the pending dictionary only if the value there is still the one it wrote.

- [ ] **Step 4: Run the tests (PASS), then the full check.** The existing `RestoresSavedQuery` and
  `ChangingSortReloadsAndSaves` in `LibraryViewModelTests` must pass unchanged.

- [ ] **Step 5: Commit** `fix(core): ui-state.json skips null entries and saves grid choices off the UI thread`

---

### Task 3: Hub unsubscription can't be skipped (minor 10)

**Files:**
- Modify: `src/Matinee.App/Features/Shell/ShellContext.cs` (`ServerPageViewModel`)
- Test: `tests/Matinee.App.Tests/ShellViewModelTests.cs`

**Interfaces:**
- Produces:
  - `protected sealed override void OnClosed()`: unsubscribes from `UserDataHub`, then calls `OnPageClosed()`.
  - `protected virtual void OnPageClosed() { }`.
  - Task 4 overrides `OnPageClosed`.

- [ ] **Step 1: Write the failing test.** Add a private test page
  `sealed class ClosingPage(ShellContext c) : ServerPageViewModel(c)`. Its `LoadAsync` returns `Task.CompletedTask`,
  it overrides `OnUserDataChanged` to count changes, and it overrides `OnPageClosed` to set `ClosedHookRan`.

```csharp
[Fact]
public async Task ClosedPageStopsListeningAndRunsItsHook()
{
    var page = new ClosingPage(_f.Context);
    page.Close();
    await _f.Context.UserData.SetPlayedAsync(ShellFixture.Item("m1"), true);

    Assert.True(page.ClosedHookRan);
    Assert.Equal(0, page.Changes);
}
```

- [ ] **Step 2: Run it to verify it fails** (compile error: there's no `OnPageClosed`).
- [ ] **Step 3: Implement** the sealed override and the hook. `SettingsViewModel` derives from `PageViewModel`, not
  `ServerPageViewModel`, so it stays as it is.
- [ ] **Step 4: Run the test (PASS), then the full check.**
- [ ] **Step 5: Commit** `refactor(ui): a page can't skip unsubscribing from watched/favorite changes`

---

### Task 4: The spinner stays up during a newer load; query tokens are disposed (minor 1)

**Files:**
- Modify: `src/Matinee.App/Navigation/PageViewModel.cs`, `src/Matinee.App/Features/Library/LibraryViewModel.cs`
- Test: `tests/Matinee.App.Tests/LibraryViewModelTests.cs`, `tests/Matinee.App.Tests/NavigatorTests.cs`

**Interfaces:**
- Consumes: `OnPageClosed()` (Task 3).
- Produces: in `PageViewModel.RunLoadAsync`, only the newest load sets `IsLoading = false` and writes `ErrorMessage`,
  using a private `int _loadGeneration` incremented at each start.

- [ ] **Step 1: Write the failing tests**

```csharp
// LibraryViewModelTests
[Fact]
public async Task SpinnerStaysWhileANewerSortLoads()
{
    var vm = await Loaded(Create());
    var hold = new TaskCompletionSource();
    _f.Server.BeforeCall = (name, _) => name == nameof(IMediaServer.GetLibraryItemsAsync) && _queries.Count >= 2
        ? hold.Task : Task.CompletedTask;

    vm.Sort = LibrarySort.Rating;     // load 2 (gets through)
    var first = vm.CurrentLoad!;
    vm.Sort = LibrarySort.Runtime;    // load 3 (held)
    await first;

    Assert.True(vm.IsLoading);
    hold.SetResult();
    await vm.CurrentLoad!;
    Assert.False(vm.IsLoading);
}
```

  Adjust the hold condition to the fake's actual call names, so the *newest* load is the held one and the older
  one finishes first. The assertion is what matters: `IsLoading` stays true until the newest load ends.

```csharp
// NavigatorTests (or a PageViewModel test there)
[Fact]
public async Task SupersededLoadFailureDoesNotShowAnError()
```

  This test uses a test page whose first load throws after the second one has started. Once both have finished,
  `ErrorMessage` is null.

- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement.**
  - `PageViewModel`: add the generation counter.
  - `LibraryViewModel.LoadAsync`: cancel and dispose the previous `_queryLifetime` before replacing it.
  - Override `OnPageClosed` to dispose the current one.
- [ ] **Step 4: Run the tests (PASS), then the full check.**
- [ ] **Step 5: Commit** `fix(ui): a quick second sort change keeps the spinner, and old query tokens are freed`

---

### Task 5: Grid cards built later show changes made since their page was fetched (minor 2)

**Files:**
- Modify: `src/Matinee.App/Features/Library/LibraryViewModel.cs`
- Test: `tests/Matinee.App.Tests/LibraryViewModelTests.cs`

**Interfaces:**
- Produces:
  - A private `Dictionary<string, UserDataChange> _changes`, filled in `OnUserDataChanged`. The change is merged per
    item: a later `Played` keeps an earlier `IsFavorite`.
  - `Card(MediaItem)` applies the stored change to each new card.
  - The dictionary is cleared when a new query source replaces `Items`, since the new source fetches fresh state.

- [ ] **Step 1: Write the failing test**

```csharp
[Fact]
public async Task CardMadeAfterAChangeShowsIt()
{
    var vm = await Loaded(Create());
    _f.Server.LibraryPage = (_, _, start, count) => Page("m", 300, start, count); // more than one screen
    await vm.RetryCommand.ExecuteAsync(null);

    var far = Assert.IsType<MediaItem>(vm.Items.Get(0)) with { Id = "m250", Name = "m250" };
    await _f.Context.UserData.SetFavoriteAsync(far, true);
    await _f.Context.UserData.SetPlayedAsync(far, true);
    await vm.Items.EnsureLoadedAsync(250); // use the source's real "load this index" call

    var card = vm.SlotFor(250).Card!;
    Assert.True(card.IsFavorite);
    Assert.True(card.Played);
}
```

  Use whatever `PagedItemSource` exposes to load the page holding index 250 (read
  `src/Matinee.App/Features/Library/PagedItemSource.cs`). The test needs that slot to be created *after* both
  changes.

- [ ] **Step 2: Run it to verify it fails.**
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run the test (PASS), then the full check.**
- [ ] **Step 5: Commit** `fix(ui): library cards made while scrolling show recent watched/favorite changes`

---

### Task 6: The sort dropdown stops using a reflection binding (minor 9)

**Files:**
- Modify: `src/Matinee.App/Features/Library/LibraryViewModel.cs`, `src/Matinee.App/Features/Library/LibraryView.axaml`
- Test: `tests/Matinee.App.Tests/LibraryViewModelTests.cs`, `tests/Matinee.App.Tests/LibraryViewTests.cs`

**Interfaces:**
- Produces: `public SortOption SelectedSortOption { get; set; }`. The getter returns the `SortOptions` entry for
  `Sort`, and the setter sets `Sort`. It raises `PropertyChanged` whenever `Sort` changes. The `ComboBox` binds
  `SelectedItem="{Binding SelectedSortOption}"`, and `SelectedValueBinding`/`SelectedValue` are removed.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public async Task SelectedSortOptionFollowsSort()
{
    var vm = await Loaded(Create());
    vm.SelectedSortOption = LibraryViewModel.SortOptions.Single(o => o.Sort == LibrarySort.Runtime);
    Assert.Equal(LibrarySort.Runtime, vm.Sort);
    vm.Sort = LibrarySort.Name;
    Assert.Equal("Name", vm.SelectedSortOption.Label);
}

[Fact]
public void LibraryViewHasNoReflectionBindings() =>
    Assert.DoesNotContain("ReflectionBinding",
        File.ReadAllText(Path.Combine(RepoRoot, "src/Matinee.App/Features/Library/LibraryView.axaml")));
```

  For `RepoRoot`, use the helper the App tests already have for finding repository files, if there is one. If not,
  walk up from `AppContext.BaseDirectory` to the folder holding `Matinee.slnx`.

- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run (PASS), then the full check.** The existing sort test in `LibraryViewTests` must still pass.
- [ ] **Step 5: Commit** `fix(ui): the sort dropdown uses a compiled binding`

---

### Task 7: Favorite badge in a badge row (feedback 1)

**Files:**
- Create: `src/Matinee.App/Features/Cards/CardBadges.axaml` (+ `.axaml.cs`): one `UserControl` holding the row, used
  by both card templates.
- Modify: `PosterCard.axaml`, `LandscapeCard.axaml`, `src/Matinee.App/Theme/Controls.axaml`
- Test: `tests/Matinee.App.Tests/MediaCardViewModelTests.cs` (headless)

**Interfaces:**
- Consumes: `MediaCardViewModel.IsFavorite`, `.Played` (both exist).
- Produces:
  - `CardBadges`: a horizontal `StackPanel` (`Spacing="4"`), aligned top-right with a 6 margin. Its children, in
    order:
    1. `Border.badge.favorite`, holding `IconHeart` and shown when `IsFavorite`;
    2. `Border.badge.watched`, holding `IconWatched` and shown when `Played`.
  - A future badge is one more child here.
  - The style `Border.watched` becomes `Border.badge`: a 20-DIP circle filled with `AccentBrush`. The 6 margin moves
    to the row.
  - `Border.badge.favorite > Path` fills with `OnAccentBrush` (the heart is a filled shape). `Border.badge.watched > Path`
    keeps the stroked check.

- [ ] **Step 1: Write the failing test**

```csharp
[AvaloniaFact]
public void BadgesShowFavoriteThenWatched()
{
    var item = ShellFixture.Item("m1") with { Played = true, IsFavorite = true };
    var card = new PosterCard { DataContext = new MediaCardViewModel(item, CardShape.Poster, new RecordingActions()) };
    var window = new Window { Content = card };
    window.Show();

    var row = card.GetVisualDescendants().OfType<CardBadges>().Single();
    var shown = row.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("badge") && b.IsVisible).ToList();
    Assert.Equal(["favorite", "watched"], shown.Select(b => b.Classes.Contains("favorite") ? "favorite" : "watched"));
}
```

  Add a second case with only `IsFavorite = true`: one badge shows, and it's the heart. Run the same check against
  `LandscapeCard` as a `[Theory]` or a second test.

- [ ] **Step 2: Run it to verify it fails** (there's no `CardBadges`).
- [ ] **Step 3: Implement.** In both card templates, replace the `Border Classes="watched"` element with
  `<cards:CardBadges />`.
- [ ] **Step 4: Run (PASS), then the full check.** Launch the app and check a favorited, watched, part-watched card:
  the heart is left of the check, both are top-right, and neither touches the progress bar.
- [ ] **Step 5: Commit** `feat(ui): cards show a favorite badge beside the watched check`

---

### Task 8: "Recently added" episode posters name the show (feedback 5)

**Files:**
- Modify: `src/Matinee.App/Features/Cards/MediaCardViewModel.cs`, `src/Matinee.App/Features/Cards/PosterCard.axaml`
- Test: `tests/Matinee.App.Tests/MediaCardViewModelTests.cs`, `tests/Matinee.App.Tests/HomeViewModelTests.cs`

**Interfaces:**
- Produces:
  - In the constructor's defaults, an `Episode` gets `SeriesName ?? Name` as its title whatever the shape. On a poster,
    its default subtitle is `Labels.CodeAndName(item)` (`"S2 E5 · Title"`). Landscape defaults are unchanged.
    Explicit `title`/`subtitle` arguments still win, so the season page's episode cards don't change.
  - `PosterCard.axaml`: under the title, a muted `TextBlock` bound to `Subtitle`, trimmed, and visible only when
    `Subtitle` isn't empty.
  - The poster image is already the series poster for episodes (`ItemMapper.Poster`), and clicking the card already
    opens the episode.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public void EpisodePosterShowsSeriesNameAndCode()
{
    var episode = new MediaItem("e1", "The Return", MediaItemKind.Episode, "s1", "Dragon Ball", 2, 5, null, null, false);
    var card = new MediaCardViewModel(episode, CardShape.Poster, new RecordingActions());
    Assert.Equal("Dragon Ball", card.Title);
    Assert.Equal("S2 E5 · The Return", card.Subtitle);
}

[Fact]
public void MoviePosterHasNoSubtitle() =>
    Assert.Null(new MediaCardViewModel(ShellFixture.Item("m1"), CardShape.Poster, new RecordingActions()).Subtitle);
```

  Check the exact output of `Labels.CodeAndName` and use it in the assertion. In `HomeViewModelTests`, add a test
  where `Latest` returns a lone episode: its "Recently added" card's `Title` is the series name.

- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `fix(ui): a recently added episode's card names its show and episode`

---

### Task 9: Episodes carry their season (part of feedback 4)

**Files:**
- Modify: `src/Matinee.Core/Models/MediaItem.cs`, `src/Matinee.Jellyfin/Dto/ItemDtos.cs`,
  `src/Matinee.Jellyfin/Mapping/ItemMapper.cs`, `tests/Matinee.Jellyfin.Tests/Fixtures/items-page.json`
- Test: `tests/Matinee.Jellyfin.Tests/JellyfinServerBrowsingTests.cs`

**Interfaces:**
- Produces: `MediaItem` gains two optional trailing parameters, `string? SeasonId = null` and
  `string? SeasonName = null`, after `IsFavorite`, so every existing positional call compiles unchanged. `ItemDto`
  gains `SeasonId` and `SeasonName`. `ItemMapper.ToItem` maps both for episodes and leaves them null for other kinds.
  Both are default `BaseItemDto` fields, so no request changes. If the fixture test shows otherwise, add them to
  `fields=`.

- [ ] **Step 1: Write the failing test.** Give the fixture's episode `"SeasonId": "season-2"` and
  `"SeasonName": "Season 2"`, then assert that the mapped episode has `SeasonId == "season-2"` and
  `SeasonName == "Season 2"` and that a movie in the same page has both null.
- [ ] **Step 2: Run it to verify it fails.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `feat(jellyfin): episodes carry their season's ID and name`

---

### Task 10: Links from an episode to its season and show, and from a season to its show (feedback 4)

**Files:**
- Modify: `src/Matinee.App/Features/Shell/ShellViewModel.cs`, `src/Matinee.App/Features/Details/DetailsViewModel.cs`,
  `DetailsView.axaml`, `src/Matinee.App/Features/Series/SeasonViewModel.cs`, `SeasonView.axaml`
- Test: `tests/Matinee.App.Tests/DetailsViewModelTests.cs`, `tests/Matinee.App.Tests/SeriesViewModelTests.cs`

**Interfaces:**
- Consumes: `MediaItem.SeasonId`, `.SeasonName` (Task 9).
- Produces on `ShellViewModel`:
  - `public void OpenSeries(string seriesId, string? seriesName)`: pushes a `SeriesViewModel` for a stub
    `MediaItem(seriesId, seriesName ?? "", Series, …)`. The series page loads its own details and resets its buttons
    from them.
  - `public Task OpenSeasonAsync(MediaItem episode)`: fetches `GetSeasonsAsync(episode.SeriesId)` and finds the one
    with `Id == episode.SeasonId`. It then pushes `SeasonViewModel` exactly as `Open` does for a season, so the season
    page gets the real season item and its buttons are right. It runs through `Context.Guard`. If the server can't be
    reached, it shows the usual `"Can't reach {server}."` notice. If the season isn't found, it does nothing.
- Produces on `DetailsViewModel` (episodes only, all null or false for movies):
  - `string? SeriesName`, `string? SeasonLabel` (`SeasonName ?? $"Season {SeasonNumber}"`), and `string? EpisodeCode`
    (`Labels.EpisodeCode`);
  - `bool HasSeriesLink` (needs `SeriesId`) and `bool HasSeasonLink` (needs `SeriesId` and `SeasonId`);
  - `OpenSeriesCommand` and `OpenSeasonCommand`, which call the shell through a new `ShellViewModel? shell`
    constructor argument (optional, last). `ShellViewModel.Open` passes `this`.
- Produces on `SeasonViewModel`: `bool HasSeriesLink` (`Season.SeriesId` not null) and `OpenSeriesCommand`, which
  calls `shell.OpenSeries(Season.SeriesId, SeriesName)`.
- Views:
  - `DetailsView`: the muted line above the title becomes a horizontal row, for example
    `[Dragon Ball] › [Season 2] · S2 E5`. The bracketed parts are `Button.link`. Without a season link, it's
    `[Dragon Ball] · S2 E5`. Movies show nothing there, as now.
  - `SeasonView`: the show name above the season title becomes a `Button.link` when `HasSeriesLink`, and stays plain
    text otherwise.

- [ ] **Step 1: Write the failing tests**

```csharp
// DetailsViewModelTests
[Fact]
public async Task EpisodeLinksOpenItsShowAndSeason()
{
    var season = new MediaItem("season-2", "Season 2", MediaItemKind.Season, "s1", "Dragon Ball", 2, null, null, null, false);
    _f.Server.Seasons = _ => [season];
    var episode = new MediaItem("e1", "The Return", MediaItemKind.Episode, "s1", "Dragon Ball", 2, 5, null, null, false,
        SeasonId: "season-2", SeasonName: "Season 2");
    // Details for e1 returns `episode`; set _f.Server.Details as the other tests do.
    var shell = new ShellViewModel(_f.Context);
    shell.Open(episode);
    var details = Assert.IsType<DetailsViewModel>(shell.Pages.Current);
    await details.CurrentLoad!;

    Assert.Equal(("Dragon Ball", "Season 2"), (details.SeriesName, details.SeasonLabel));
    await details.OpenSeasonCommand.ExecuteAsync(null);
    Assert.Equal("season-2", Assert.IsType<SeasonViewModel>(shell.Pages.Current).Season.Id);

    shell.Pages.GoBack();
    details.OpenSeriesCommand.Execute(null);
    Assert.Equal("s1", Assert.IsType<SeriesViewModel>(shell.Pages.Current).Series.Id);
}

[Fact]
public async Task EpisodeWithoutSeasonIdHidesOnlyTheSeasonLink()
// HasSeriesLink true, HasSeasonLink false.

[Fact]
public async Task MovieHasNoEpisodeLinks()
// HasSeriesLink false, HasSeasonLink false.

[Fact]
public async Task OpenSeasonWhileOfflineNotifies()
// _f.Server.Throws["GetSeasonsAsync"] = new HttpRequestException(); the page stays, and _f.Notices has "Can't reach …".

// SeriesViewModelTests
[Fact]
public void SeasonPageLinksBackToItsShow()
// A SeasonViewModel for a season with SeriesId "s1": HasSeriesLink true, and OpenSeriesCommand pushes a
// SeriesViewModel for "s1".
```

  Use the key format `FakeMediaServer.Throws` actually expects for the offline test.

- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run (PASS), then the full check.** Launch the app and click an episode in Next Up: both links work,
  and Back returns to the episode.
- [ ] **Step 5: Commit** `feat(ui): an episode links to its season and show, and a season to its show`

---

### Task 11: Refresh button and F5 (feedback 2, minor 7)

**Files:**
- Modify: `src/Matinee.App/Features/Shell/ShellViewModel.cs`, `ShellView.axaml`, `src/Matinee.App/Theme/Icons.axaml`
- Test: `tests/Matinee.App.Tests/ShellViewModelTests.cs`

**Interfaces:**
- Produces:
  - `[RelayCommand] private async Task ReloadAllAsync()`, which generates `ReloadAllCommand`. In order, it:
    1. calls `_context.Collections.Invalidate()`;
    2. drops the cached `_libraries`, then fetches them again (`GetLibrariesAsync`);
    3. reconciles the rail;
    4. runs `Pages.Current?.RetryCommand`.

    Steps 1 and 2 start before the page reload, but the page reload doesn't wait for them.
  - Rail reconciliation keeps a library's existing `RailItem` when its `Library.Id` is still there, so the selected
    entry stays the same object and stays highlighted. It removes items whose library is gone and inserts new ones in
    server order, between Home and Search. A failed fetch leaves the rail as it is. Neither the selection nor the back
    stack changes.
  - `_railFilled` goes away: the first fill is the same reconciliation, run against a rail that has no libraries yet.
  - `Refresh()` (after playback) is unchanged: it reloads the page only.
  - `IconRefresh`: a circular arrow in the same 24-unit stroked style as `IconSeekBack`.
  - `ShellView`: a `Button.rail` above Settings, docked to the bottom. It has `ToolTip.Tip="Refresh (F5)"` and binds
    `ReloadAllCommand`. Add `<KeyBinding Gesture="F5" Command="{Binding ReloadAllCommand}" />`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public async Task ReloadAllPicksUpANewLibraryAndKeepsThePage()
{
    _f.Server.Libraries = [Movies];
    var shell = new ShellViewModel(_f.Context);
    await shell.StartAsync();
    shell.Selected = shell.Rail[1];               // Movies
    var moviesItem = shell.Rail[1];
    var page = shell.Pages.Current;

    _f.Server.Libraries = [Movies, Collections];
    await shell.ReloadAllCommand.ExecuteAsync(null);

    Assert.Equal(["Home", "Movies", "Collections", "Search"], shell.Rail.Select(r => r.Label));
    Assert.Same(moviesItem, shell.Selected);
    Assert.Same(page, shell.Pages.Current);
}

[Fact]
public async Task ReloadAllKeepsTheBackStack()
// Push a details page over Home and reload all: CanGoBack is still true and Current is the same page.

[Fact]
public async Task ReloadAllWhileOfflineKeepsTheRail()
// After a successful start, make GetLibrariesAsync throw (Throws) and reload all: the rail labels are unchanged.

[Fact]
public async Task ReloadAllRebuildsTheCollectionIndex()
// ContainingAsync once, change the fake's collection members, ReloadAll, ContainingAsync again: the new membership.

[Fact]
public async Task ReloadAllDropsARemovedLibrary()
```

  Reuse the `MediaLibrary` constants `ShellViewModelTests` already has, or add `Movies` and `Collections` the same
  way.

- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run (PASS), then the full check.** The existing `HomeRetryAfterOutageFillsTheRail` and
  `RailBuiltFromLibrariesInOrderWithIcons` must pass unchanged. Then launch the app, create a collection in Jellyfin's
  web app, press F5, and check that it appears without leaving the page.
- [ ] **Step 5: Commit** `feat(ui): a refresh button and F5 reload the page, the libraries and the collections`

---

### Task 12: Closing while minimized keeps "maximized" (minor 8)

**Files:**
- Modify: `src/Matinee.App/Platform/WindowPlacementRules.cs`, `src/Matinee.App/MainWindow.axaml.cs`
- Test: `tests/Matinee.App.Tests/WindowPlacementRulesTests.cs`

**Interfaces:**
- Produces:
  - `public static bool SavedAsMaximized(WindowState current, WindowState beforeFullscreen, WindowState lastShown)`.
    It returns true when `current` is `Maximized`, or when `current` is `FullScreen` and `beforeFullscreen` is
    `Maximized`, or when `current` is `Minimized` and `lastShown` is `Maximized`.
  - `MainWindow` tracks `_lastShownState`: the last `WindowState` that was `Normal` or `Maximized`, updated on the
    `WindowStateProperty` change. `SavePlacement` uses the new rule.

- [ ] **Step 1: Write the failing test**

```csharp
[Theory]
[InlineData(WindowState.Maximized, WindowState.Normal, WindowState.Normal, true)]
[InlineData(WindowState.FullScreen, WindowState.Maximized, WindowState.Maximized, true)]
[InlineData(WindowState.FullScreen, WindowState.Normal, WindowState.Normal, false)]
[InlineData(WindowState.Minimized, WindowState.Normal, WindowState.Maximized, true)]
[InlineData(WindowState.Minimized, WindowState.Normal, WindowState.Normal, false)]
[InlineData(WindowState.Normal, WindowState.Maximized, WindowState.Maximized, false)]
public void SavedAsMaximizedFollowsTheLastShownState(WindowState current, WindowState beforeFullscreen,
    WindowState lastShown, bool expected) =>
    Assert.Equal(expected, WindowPlacementRules.SavedAsMaximized(current, beforeFullscreen, lastShown));
```

- [ ] **Step 2: Run it to verify it fails.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run (PASS), then the full check.** Manual: maximize, minimize, close from the taskbar, then relaunch.
  The window should open maximized. If a second monitor with different scaling is available, move the window there,
  close, relaunch, and check the size didn't drift. Write the result in the minors note (Task 14). A drift goes in as
  an open item, not a fix in this plan.
- [ ] **Step 5: Commit** `fix(ui): closing while minimized remembers a maximized window`

---

### Task 13: The hidden mpv drains events and its teardown is bounded (minors 5, 6)

**Files:**
- Modify: `src/Matinee.Mpv/MpvFrameGrabber.cs`
- Test: `tests/Matinee.Mpv.Tests/MpvFrameGrabberTests.cs` (existing; add to it)

**Interfaces:**
- Produces:
  - `Pump` returns `bool`: true when it handled an event other than `None`. In `Loop`, the idle branch becomes
    `while (Pump(0)) { }`.
  - `DisposeAsync` runs the join and `Destroy()` in one background task and awaits that task with
    `WaitAsync(JoinTimeout)`. A timeout leaves the task running and returns.
  - New `internal Action? BeforeDestroy { get; set; }` test hook, called at the start of `Destroy()`, next to the
    existing internal test-hook style (`DiskImageCache.AfterHit`). Make internals visible to `Matinee.Mpv.Tests` if
    they aren't already.

- [ ] **Step 1: Write the failing test (minor 6)**

```csharp
[Fact]
public async Task DisposeReturnsWithinTheBoundWhenDestroyHangs()
{
    var release = new ManualResetEventSlim();
    var grabber = /* create as the other tests in this file do */;
    grabber.BeforeDestroy = () => release.Wait();

    var sw = Stopwatch.StartNew();
    await grabber.DisposeAsync();
    sw.Stop();
    release.Set();

    Assert.True(sw.Elapsed < TimeSpan.FromSeconds(7), $"took {sw.Elapsed}");
}
```

- [ ] **Step 2: Run it to verify it fails** (it hangs until `release`, so set the test's timeout or rely on xUnit's
  timeout attribute and expect a fail).
- [ ] **Step 3: Implement** both changes. Minor 5 gets no new test. The loop has no seam for counting events per
  wake-up, and adding one for a two-line change would cost more than it proves. The existing grabber tests (open,
  grab, dispose) must keep passing, and the reviewer checks the loop by reading it.
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `fix(mpv): the preview mpv drains its events and its teardown is time-limited`

---

### Task 14: README and the notes (minor 11, closing out)

**Files:**
- Modify: `README.md`, `docs/superpowers/notes/2026-11-20-qol-deferred-minors.md`,
  `docs/superpowers/notes/2026-11-20-qol-feedback.md`

- [ ] **Step 1:** Add `spikes/TrickplaySpike` to the README's Project layout table, under `spikes/VideoOverlaySpike`:
  "A throwaway measurement of mpv options for making seek-bar previews."
- [ ] **Step 2:** Add the refresh button/F5 to the README's features (and F5 to the keys section if it lists shell
  keys).
- [ ] **Step 3:** At the top of each note, add `**Status 2026-11-xx:** all done in plan 10
  (docs/superpowers/plans/2026-11-20-qol-followups.md)`, in the style of `2026-11-17-plan2-feedback.md`. Record the
  Task 12 manual result, and say minor 7 is closed by the refresh (not Retry, with the reason from this plan's header).
- [ ] **Step 4:** Run the full check.
- [ ] **Step 5: Commit** `docs: QoL follow-ups done; README lists the trickplay spike and refresh`
