using Matinee.App.Features.Library;
using Matinee.Core;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public class PagedItemSourceTests
{
    private const int Total = 250;
    private readonly List<(int Start, int Count)> _fetches = [];
    private readonly FakeTimeProvider _time = new();

    private static MediaItem Item(int i) => new($"m{i}", $"Movie {i}", MediaItemKind.Movie, null, null, null, null, null, null, false);

    private Func<int, int, CancellationToken, Task<PagedResult<MediaItem>>> Fetch(Func<int, Task>? before = null) =>
        async (start, count, _) =>
        {
            lock (_fetches) _fetches.Add((start, count));
            if (before is not null) await before(start);
            var items = Enumerable.Range(start, Math.Max(0, Math.Min(count, Total - start))).Select(Item).ToList();
            return new PagedResult<MediaItem>(items, Total);
        };

    [Fact]
    public async Task InitializeLoadsFirstPageAndCount()
    {
        var source = new PagedItemSource(Fetch(), 100, _time);

        await source.InitializeAsync(CancellationToken.None);

        Assert.Equal(Total, source.Count);
        Assert.Equal("m99", source.Get(99)?.Id);
        Assert.Equal([(0, 100)], _fetches);
    }

    [Fact]
    public async Task FirstAccessLoadsPageOnce()
    {
        var source = new PagedItemSource(Fetch(), 100, _time);
        await source.InitializeAsync(CancellationToken.None);
        var loaded = new TaskCompletionSource<(int, int)>();
        source.RangeLoaded += (start, count) => loaded.TrySetResult((start, count));

        Assert.Null(source.Get(150)); // starts the load
        Assert.Equal((100, 100), await loaded.Task);

        Assert.Equal("m150", source.Get(150)?.Id);
        Assert.Equal("m199", source.Get(199)?.Id);
        Assert.Equal([(0, 100), (100, 100)], _fetches);
    }

    [Fact]
    public async Task ConcurrentAccessToSamePageFetchesOnce()
    {
        var gate = new TaskCompletionSource();
        var source = new PagedItemSource(Fetch(start => start == 0 ? Task.CompletedTask : gate.Task), 100, _time);
        await source.InitializeAsync(CancellationToken.None);

        var readers = Enumerable.Range(0, 50).Select(i => Task.Run(() => source.Get(100 + i))).ToArray();
        await Task.WhenAll(readers);
        gate.SetResult();

        lock (_fetches) Assert.Equal(1, _fetches.Count(f => f.Start == 100));
    }

    [Fact]
    public async Task FailedPageRetriesAfterDelay()
    {
        var fail = true;
        var source = new PagedItemSource(Fetch(start => start == 100 && fail ? Task.FromException(new HttpRequestException("down")) : Task.CompletedTask), 100, _time);
        await source.InitializeAsync(CancellationToken.None);
        var failed = new TaskCompletionSource();
        source.PageFailed += (_, _) => failed.TrySetResult();

        source.Get(100);
        await failed.Task;
        fail = false;

        source.Get(100); // too soon
        lock (_fetches) Assert.Equal(1, _fetches.Count(f => f.Start == 100));

        _time.Advance(TimeSpan.FromSeconds(2));
        var loaded = new TaskCompletionSource();
        source.RangeLoaded += (_, _) => loaded.TrySetResult();
        source.Get(100);
        await loaded.Task;

        Assert.Equal("m100", source.Get(100)?.Id);
        lock (_fetches) Assert.Equal(2, _fetches.Count(f => f.Start == 100));
    }

    [Fact]
    public async Task OutOfRangeIsNull()
    {
        var source = new PagedItemSource(Fetch(), 100, _time);
        await source.InitializeAsync(CancellationToken.None);

        Assert.Null(source.Get(-1));
        Assert.Null(source.Get(Total));
        Assert.Equal([(0, 100)], _fetches);
    }
}
