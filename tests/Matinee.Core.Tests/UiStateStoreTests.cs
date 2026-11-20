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
    public void QueryRoundTripsPerKey()
    {
        new UiStateStore(_dir).SaveQuery("lib-1", Query);

        var store = new UiStateStore(_dir);
        Assert.Equal(Query, store.QueryFor("lib-1"));
        Assert.Equal(LibraryQuery.Default, store.QueryFor("lib-2"));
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
    public void SavingQueryKeepsWindow()
    {
        var store = new UiStateStore(_dir);
        store.SaveWindow(Placement);
        store.SaveQuery("lib-1", Query);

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
}
