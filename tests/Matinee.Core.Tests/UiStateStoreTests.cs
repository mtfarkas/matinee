using Matinee.Core.Settings;

namespace Matinee.Core.Tests;

public sealed class UiStateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "matinee-tests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "ui-state.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static readonly LibraryQuery Query = new(LibrarySort.DateAdded, true, true, false);
    private static readonly WindowPlacement Placement = new(-1600, 120, 1400, 900, true);

    [Fact]
    public void MissingFileIsEmpty()
    {
        var store = new UiStateStore(_dir);

        Assert.Null(store.Load().Window);
        Assert.Empty(store.Load().Queries);
        Assert.Equal(LibraryQuery.Default, store.QueryFor("lib-1"));
    }

    [Fact]
    public async Task QueryRoundTripsPerKey()
    {
        await new UiStateStore(_dir).SaveQuery("lib-1", Query);

        var store = new UiStateStore(_dir);
        Assert.Equal(Query, store.QueryFor("lib-1"));
        Assert.Equal(LibraryQuery.Default, store.QueryFor("lib-2"));
    }

    [Fact]
    public async Task FiltersRoundTripButNotTheJumpCount()
    {
        var query = Query with
        {
            Genres = ["Drama", "Sci-Fi & Fantasy"], OfficialRatings = ["PG-13"], Years = YearRange.Decade(1990), NameLessThan = "m",
        };
        await new UiStateStore(_dir).SaveQuery("lib-1", query);

        Assert.Equal(query with { NameLessThan = null }, new UiStateStore(_dir).QueryFor("lib-1"));
    }

    [Fact]
    public void FileWithoutFiltersReadsAsNoFilters()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{"Window":null,"Queries":{"y":{"Sort":"Rating","Descending":true,"UnwatchedOnly":true,"FavoritesOnly":false}}}""");

        Assert.Equal(new LibraryQuery(LibrarySort.Rating, true, true, false), new UiStateStore(_dir).QueryFor("y"));
    }

    [Fact]
    public void HalfAYearRangeIsDropped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{"Window":null,"Queries":{"y":{"Sort":"Name","Descending":false,"UnwatchedOnly":false,"FavoritesOnly":false,"YearFrom":1990,"Genres":["Drama",null]}}}""");

        Assert.Equal(LibraryQuery.Default with { Genres = ["Drama"] }, new UiStateStore(_dir).QueryFor("y"));
    }

    [Fact]
    public void SavingWindowKeepsQueries()
    {
        var store = new UiStateStore(_dir);
        store.SaveQuery("lib-1", Query);
        store.SaveWindow(Placement);

        var reloaded = new UiStateStore(_dir).Load();
        Assert.Equal(Placement, reloaded.Window);
        Assert.Equal(Query, reloaded.Queries["lib-1"]);
    }

    [Fact]
    public async Task SavingQueryKeepsWindow()
    {
        var store = new UiStateStore(_dir);
        store.SaveWindow(Placement);
        await store.SaveQuery("lib-1", Query);

        Assert.Equal(Placement, new UiStateStore(_dir).Load().Window);
    }

    [Fact]
    public void CorruptFileReadsAsEmpty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        var state = new UiStateStore(_dir).Load();

        Assert.Null(state.Window);
        Assert.Empty(state.Queries);
    }

    [Fact]
    public void UnknownSortValueFallsBackToDefault()
    {
        new UiStateStore(_dir).SaveWindow(Placement);
        var json = File.ReadAllText(FilePath);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, json.TrimEnd().TrimEnd('}') +
            ", \"Queries\": { \"lib-1\": { \"Sort\": \"Banana\", \"Descending\": true, \"UnwatchedOnly\": true, \"FavoritesOnly\": false } } }");

        var store = new UiStateStore(_dir);

        Assert.Equal(LibraryQuery.Default with { Descending = true, UnwatchedOnly = true }, store.QueryFor("lib-1"));
        Assert.Equal(Placement, store.Load().Window);
    }

    [Fact]
    public void NullQueryEntryIsSkipped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{"Window":null,"Queries":{"x":null,"y":{"Sort":"Rating","Descending":true,"UnwatchedOnly":false,"FavoritesOnly":false}}}""");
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
        Assert.Equal(Enum.GetValues<LibrarySort>()[^1], store.QueryFor("lib-1").Sort);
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

    [Fact]
    public async Task FailedWriteKeepsTheChoiceForTheSession()
    {
        Directory.CreateDirectory(FilePath); // a folder where the file should be: every write fails
        var store = new UiStateStore(_dir);

        await store.SaveQuery("lib-1", Query);

        Assert.Equal(Query, store.QueryFor("lib-1"));
    }

    [Fact]
    public async Task FastToggleNeverShowsTheMiddleChoice()
    {
        var store = new UiStateStore(_dir);
        var writes = 0;
        using var third = new ManualResetEventSlim();
        store.BeforeQueryWrite = () =>
        {
            if (Interlocked.Increment(ref writes) == 3) third.Wait(TimeSpan.FromSeconds(10));
        };
        var on = Query with { UnwatchedOnly = true };
        var off = Query with { UnwatchedOnly = false };

        _ = store.SaveQuery("lib-1", on);
        var second = store.SaveQuery("lib-1", off);
        var last = store.SaveQuery("lib-1", on);
        await second; // "off" is on disk; the last "on" is still waiting to be written

        Assert.Equal(on, store.QueryFor("lib-1"));
        third.Set();
        await last;
        Assert.Equal(on, store.QueryFor("lib-1"));
    }
}
