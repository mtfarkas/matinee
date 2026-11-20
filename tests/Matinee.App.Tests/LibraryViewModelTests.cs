using Matinee.App.Features.Library;
using Matinee.App.Features.Shell;
using Matinee.Core;

namespace Matinee.App.Tests;

public sealed class LibraryViewModelTests : IDisposable
{
    private static readonly MediaLibrary Movies = new("lib-movies", "Movies", LibraryKind.Movies);
    private readonly ShellFixture _f = new();
    private readonly List<LibraryQuery> _queries = [];

    public LibraryViewModelTests() =>
        _f.Server.LibraryPage = (_, query, start, count) =>
        {
            lock (_queries) _queries.Add(query);
            return Page("m", 30, start, count);
        };

    public void Dispose() => _f.Dispose();

    private static PagedResult<MediaItem> Page(string prefix, int total, int start, int count) =>
        new(Enumerable.Range(start, Math.Max(0, Math.Min(count, total - start)))
            .Select(i => new MediaItem($"{prefix}{i}", $"{prefix}{i}", MediaItemKind.Movie, null, null, null, null, null, null, false))
            .ToList(), total);

    private LibraryViewModel Create() => new(Movies, _f.Context, new ShellViewModel(_f.Context));

    private static async Task<LibraryViewModel> Loaded(LibraryViewModel vm)
    {
        vm.OnViewportWidthChanged(1000);
        await vm.OnNavigatedToAsync(CancellationToken.None);
        return vm;
    }

    private static IEnumerable<string> ShownIds(LibraryViewModel vm) =>
        vm.Rows.SelectMany(r => r.Slots).Select(s => s.Card?.Item.Id).OfType<string>();

    [Fact]
    public async Task RestoresSavedQuery()
    {
        var saved = new LibraryQuery(LibrarySort.DateAdded, true, true, false);
        await _f.Context.UiState.SaveQuery("lib-movies", saved);

        var vm = await Loaded(Create());

        Assert.Equal((LibrarySort.DateAdded, true, true, false), (vm.Sort, vm.Descending, vm.UnwatchedOnly, vm.FavoritesOnly));
        Assert.Equal(saved, _queries[0]);
    }

    [Fact]
    public async Task ChangingSortReloadsAndSaves()
    {
        var vm = await Loaded(Create());

        vm.Sort = LibrarySort.Rating;
        await vm.CurrentLoad!;

        var expected = new LibraryQuery(LibrarySort.Rating, true, false, false);
        Assert.Equal(expected, _queries[^1]);
        Assert.Equal(expected, _f.Context.UiState.QueryFor("lib-movies"));
        Assert.Equal(30, ShownIds(vm).Count());
    }

    [Fact]
    public async Task SortChangeResetsDirection()
    {
        var vm = await Loaded(Create());

        vm.Sort = LibrarySort.Rating;
        Assert.True(vm.Descending);
        vm.Descending = false;
        vm.Sort = LibrarySort.Name;
        Assert.False(vm.Descending);
        vm.Descending = true;
        vm.Sort = LibrarySort.DateAdded;
        await vm.CurrentLoad!;

        Assert.True(vm.Descending);
        Assert.Equal(new LibraryQuery(LibrarySort.DateAdded, true, false, false), _queries[^1]);
    }

    [Fact]
    public async Task SlowOldPageNeverLandsInNewGrid()
    {
        var oldGate = new TaskCompletionSource();
        var calls = 0;
        _f.Server.BeforeCall = (member, _) =>
            member == "GetLibraryItemsAsync" && Interlocked.Increment(ref calls) == 1 ? oldGate.Task : Task.CompletedTask;
        _f.Server.LibraryPage = (_, query, start, count) =>
        {
            lock (_queries) _queries.Add(query);
            return query.Sort == LibrarySort.Rating ? Page("new", 5, start, count) : Page("old", 30, start, count);
        };
        var vm = Create();
        vm.OnViewportWidthChanged(1000);

        var first = vm.OnNavigatedToAsync(CancellationToken.None);
        vm.Sort = LibrarySort.Rating; // while the first page is still held
        await vm.CurrentLoad!;
        oldGate.SetResult();
        await first;

        Assert.Equal(["new0", "new1", "new2", "new3", "new4"], ShownIds(vm));
        Assert.Equal(5, vm.Items.Count);
    }

    [Fact]
    public async Task FilterEmptyMessage()
    {
        _f.Server.LibraryPage = (_, query, start, count) => query.UnwatchedOnly || query.FavoritesOnly
            ? new PagedResult<MediaItem>([], 0)
            : Page("m", 30, start, count);
        var vm = await Loaded(Create());
        Assert.Equal("This library is empty.", vm.EmptyMessage);

        vm.UnwatchedOnly = true;
        await vm.CurrentLoad!;
        Assert.True(vm.IsEmpty);
        Assert.Equal("Nothing unwatched here.", vm.EmptyMessage);

        vm.FavoritesOnly = true;
        await vm.CurrentLoad!;
        Assert.Equal("No unwatched favorites here.", vm.EmptyMessage);

        vm.UnwatchedOnly = false;
        await vm.CurrentLoad!;
        Assert.Equal("No favorites here.", vm.EmptyMessage);
    }

    [Fact]
    public async Task PlayedChangeDoesNotDropItemUnderUnwatchedFilter()
    {
        await _f.Context.UiState.SaveQuery("lib-movies", LibraryQuery.Default with { UnwatchedOnly = true });
        var vm = await Loaded(Create());
        var card = vm.Rows[0].Slots[0].Card!;

        await _f.Context.UserData.SetPlayedAsync(card.Item, true);

        Assert.Same(card, vm.Rows[0].Slots[0].Card);
        Assert.True(card.Played);
    }

    [Fact]
    public async Task SpinnerStaysWhileANewerSortLoads()
    {
        var vm = await Loaded(Create());
        var holds = new Queue<TaskCompletionSource>([new(), new()]);
        var held = new List<TaskCompletionSource>();
        _f.Server.BeforeCall = (name, _) =>
        {
            if (name != nameof(IMediaServer.GetLibraryItemsAsync) || holds.Count == 0) return Task.CompletedTask;
            var hold = holds.Dequeue();
            held.Add(hold);
            return hold.Task;
        };

        vm.Sort = LibrarySort.Rating; // held
        var first = vm.CurrentLoad!;
        vm.Sort = LibrarySort.Runtime; // held, and supersedes the first
        held[0].SetResult();
        await first;

        Assert.True(vm.IsLoading);
        held[1].SetResult();
        await vm.CurrentLoad!;
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task CardMadeAfterAChangeShowsIt()
    {
        var vm = await Loaded(Create()); // no slot has been asked for yet, so no card exists
        var item = vm.Items.Get(25)!;

        await _f.Context.UserData.SetFavoriteAsync(item, true);
        await _f.Context.UserData.SetPlayedAsync(item, true);

        var card = vm.SlotFor(25).Card!;
        Assert.True(card.IsFavorite);
        Assert.True(card.Played);
    }

    [Fact]
    public async Task NewQueryForgetsOlderChanges()
    {
        var vm = await Loaded(Create());
        await _f.Context.UserData.SetFavoriteAsync(vm.Items.Get(25)!, true);

        vm.Sort = LibrarySort.Rating; // the server's answer is fresh again (the fake still says not favorite)
        await vm.CurrentLoad!;

        Assert.False(vm.SlotFor(25).Card!.IsFavorite);
    }

    [Fact]
    public async Task SelectedSortOptionFollowsSort()
    {
        var vm = await Loaded(Create());

        vm.SelectedSortOption = LibraryViewModel.SortOptions.Single(o => o.Sort == LibrarySort.Runtime);
        Assert.Equal(LibrarySort.Runtime, vm.Sort);

        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.Sort = LibrarySort.Name;
        Assert.Equal("Name", vm.SelectedSortOption.Label);
        Assert.Contains(nameof(LibraryViewModel.SelectedSortOption), raised);
    }

    [Fact]
    public async Task RetryRestoresTheScrollPosition()
    {
        var vm = await Loaded(Create());
        var restored = new List<double>();
        vm.RestoreScroll += restored.Add;

        vm.ScrollOffset = 1234;
        await vm.RetryCommand.ExecuteAsync(null);

        Assert.Equal([1234], restored);
    }

    [Fact]
    public async Task NewQueryStartsAtTheTop()
    {
        var vm = await Loaded(Create());
        var restored = new List<double>();
        vm.RestoreScroll += restored.Add;

        vm.ScrollOffset = 1234;
        vm.Sort = LibrarySort.Rating;
        await vm.CurrentLoad!;

        Assert.Empty(restored);
    }
}
