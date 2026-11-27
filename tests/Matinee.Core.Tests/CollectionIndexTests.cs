using Matinee.Core.Collections;
using Matinee.Tests.Fakes;

namespace Matinee.Core.Tests;

public sealed class CollectionIndexTests
{
    private static readonly MediaLibrary CollectionsLibrary = new("lib-coll", "Collections", LibraryKind.Collections);
    private readonly FakeMediaServer _server = new();

    private static MediaItem Item(string id, MediaItemKind kind = MediaItemKind.Movie) =>
        new(id, id, kind, null, null, null, null, null, null, false);

    private static PagedResult<MediaItem> Page(IReadOnlyList<MediaItem> all, int start, int count) =>
        new(all.Skip(start).Take(count).ToList(), all.Count);

    private void Collections(Dictionary<string, IReadOnlyList<MediaItem>> members)
    {
        _server.Libraries = [new MediaLibrary("lib-movies", "Movies", LibraryKind.Movies), CollectionsLibrary];
        var collections = members.Keys.Select(name => Item(name, MediaItemKind.Collection)).ToList();
        _server.LibraryPage = (library, _, start, count) =>
            library.Kind == LibraryKind.Collections ? Page(collections, start, count) : throw new InvalidOperationException();
        _server.CollectionPage = (id, _, start, count) => Page(members[id], start, count);
    }

    [Fact]
    public async Task FindsEveryCollectionHoldingTheItem()
    {
        Collections(new()
        {
            ["Zeta"] = [Item("m1"), Item("m2")],
            ["Alpha"] = [Item("m1")],
            ["Other"] = [Item("m3")],
        });

        var result = await new CollectionIndex(_server).ContainingAsync("m1", CancellationToken.None);

        Assert.Equal(["Alpha", "Zeta"], result.Select(c => c.Name));
    }

    [Fact]
    public async Task NoCollectionsLibraryMeansEmpty()
    {
        _server.Libraries = [new MediaLibrary("lib-movies", "Movies", LibraryKind.Movies)];

        var result = await new CollectionIndex(_server).ContainingAsync("m1", CancellationToken.None);

        Assert.Empty(result);
        Assert.DoesNotContain(_server.Calls, c => c.StartsWith("GetCollectionItemsAsync", StringComparison.Ordinal) || c.StartsWith("GetLibraryItemsAsync", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BuildsOnceAndSharesConcurrentCallers()
    {
        Collections(new() { ["A"] = [Item("m1")] });
        var gate = new TaskCompletionSource();
        _server.BeforeCall = (member, _) => member == nameof(FakeMediaServer.GetLibrariesAsync) ? gate.Task : Task.CompletedTask;
        var index = new CollectionIndex(_server);

        var first = index.ContainingAsync("m1", CancellationToken.None);
        var second = index.ContainingAsync("m2", CancellationToken.None);
        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Single(_server.Calls, c => c.StartsWith("GetLibrariesAsync", StringComparison.Ordinal));
        Assert.Single(_server.Calls, c => c.StartsWith("GetCollectionItemsAsync", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FailedBuildIsRetriedOnNextCall()
    {
        Collections(new() { ["A"] = [Item("m1")] });
        _server.Throws[nameof(FakeMediaServer.GetLibrariesAsync)] = new HttpRequestException("down");
        var index = new CollectionIndex(_server);

        await Assert.ThrowsAsync<HttpRequestException>(() => index.ContainingAsync("m1", CancellationToken.None));
        _server.Throws.Clear();
        var result = await index.ContainingAsync("m1", CancellationToken.None);

        Assert.Equal(["A"], result.Select(c => c.Name));
    }

    [Fact]
    public async Task InvalidateRebuilds()
    {
        var members = new Dictionary<string, IReadOnlyList<MediaItem>> { ["A"] = [Item("m1")] };
        Collections(members);
        var index = new CollectionIndex(_server);
        Assert.Single(await index.ContainingAsync("m1", CancellationToken.None));

        members["A"] = [Item("m2")];
        Assert.Single(await index.ContainingAsync("m1", CancellationToken.None)); // still the built map
        index.Invalidate();

        Assert.Empty(await index.ContainingAsync("m1", CancellationToken.None));
    }

    [Fact]
    public async Task PagesThroughLargeCollections()
    {
        Collections(new() { ["Big"] = Enumerable.Range(0, 250).Select(i => Item($"m{i}")).ToList() });

        var result = await new CollectionIndex(_server).ContainingAsync("m249", CancellationToken.None);

        Assert.Equal(["Big"], result.Select(c => c.Name));
        Assert.Equal(3, _server.Calls.Count(c => c.StartsWith("GetCollectionItemsAsync", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task CallerCancellationStopsOnlyTheWait()
    {
        Collections(new() { ["A"] = [Item("m1")] });
        var gate = new TaskCompletionSource();
        _server.BeforeCall = (member, _) => member == nameof(FakeMediaServer.GetLibrariesAsync) ? gate.Task : Task.CompletedTask;
        var index = new CollectionIndex(_server);
        using var cts = new CancellationTokenSource();

        var cancelled = index.ContainingAsync("m1", cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        gate.SetResult();

        Assert.Single(await index.ContainingAsync("m1", CancellationToken.None));
        Assert.Single(_server.Calls, c => c.StartsWith("GetLibrariesAsync", StringComparison.Ordinal));
    }
}
