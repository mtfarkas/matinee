using System.Net;
using Matinee.App.Images;

namespace Matinee.App.Tests;

public sealed class DiskImageCacheTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    /// <summary>Serves fixed bytes per URI; can hold every request until released; tracks concurrency.</summary>
    private sealed class ImageServer : HttpMessageHandler
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _inFlight;
        private int _requests;

        public bool Blocking { get; init; }
        public int Size { get; init; } = 1000;
        public HashSet<string> Missing { get; } = [];
        public int MaxInFlight { get; private set; }
        public int Requests => _requests;

        public void Release() => _gate.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _requests);
            var now = Interlocked.Increment(ref _inFlight);
            lock (this) MaxInFlight = Math.Max(MaxInFlight, now);
            try
            {
                if (Blocking) await _gate.Task.WaitAsync(ct);
                if (Missing.Contains(request.RequestUri!.AbsolutePath)) return new HttpResponseMessage(HttpStatusCode.NotFound);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[Size]) };
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    private DiskImageCache Create(ImageServer server, long capacity = 500L * 1024 * 1024) =>
        new(_dir.Path, new HttpClient(server), capacity);

    private static Uri Url(string key) => new($"http://pi/Items/{key}/Images/Primary");

    [Fact]
    public async Task MissDownloadsAndHitDoesNotDownloadAgain()
    {
        var server = new ImageServer();
        var cache = Create(server);

        var first = await cache.GetFileAsync(Url("a"), "a_Primary_t1_320", CancellationToken.None);
        var second = await cache.GetFileAsync(Url("a"), "a_Primary_t1_320", CancellationToken.None);

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Equal(1000, new FileInfo(first).Length);
        Assert.Equal(1, server.Requests);

        var fromNewInstance = await Create(server).GetFileAsync(Url("a"), "a_Primary_t1_320", CancellationToken.None);
        Assert.Equal(first, fromNewInstance);
        Assert.Equal(1, server.Requests); // a new instance finds it on disk too
    }

    [Fact]
    public async Task ConcurrentRequestsForSameKeyDownloadOnce()
    {
        var server = new ImageServer { Blocking = true };
        var cache = Create(server);

        var calls = Enumerable.Range(0, 10).Select(_ => cache.GetFileAsync(Url("a"), "a", CancellationToken.None)).ToArray();
        server.Release();
        var paths = await Task.WhenAll(calls);

        Assert.Equal(1, server.Requests);
        Assert.Single(paths.Distinct());
    }

    [Fact]
    public async Task NeverMoreThanFourDownloadsInFlight()
    {
        var server = new ImageServer { Blocking = true };
        var cache = Create(server);

        var calls = Enumerable.Range(0, 20).Select(i => cache.GetFileAsync(Url($"k{i}"), $"k{i}", CancellationToken.None)).ToArray();
        await Task.Delay(100);
        server.Release();
        await Task.WhenAll(calls);

        Assert.Equal(4, server.MaxInFlight);
        Assert.Equal(20, server.Requests);
    }

    [Fact]
    public async Task NotFoundReturnsNull()
    {
        var server = new ImageServer();
        server.Missing.Add("/Items/gone/Images/Primary");

        Assert.Null(await Create(server).GetFileAsync(Url("gone"), "gone", CancellationToken.None));
    }

    [Fact]
    public async Task CancelledDownloadLeavesNoPartialFile()
    {
        var server = new ImageServer { Blocking = true };
        var cache = Create(server);
        using var cts = new CancellationTokenSource();

        var call = cache.GetFileAsync(Url("a"), "a", cts.Token);
        await Task.Delay(50);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        await Task.Delay(50);
        Assert.Empty(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public async Task CancellingOneCallerKeepsDownloadForOthers()
    {
        var server = new ImageServer { Blocking = true };
        var cache = Create(server);
        using var cts = new CancellationTokenSource();

        var leaving = cache.GetFileAsync(Url("a"), "a", cts.Token);
        var staying = cache.GetFileAsync(Url("a"), "a", CancellationToken.None);
        cts.Cancel();
        server.Release();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => leaving);
        Assert.NotNull(await staying);
    }

    [Fact]
    public async Task EvictsOldestBeyondCapacity()
    {
        var server = new ImageServer { Size = 1000 };
        var cache = Create(server, capacity: 3500);

        var a = await cache.GetFileAsync(Url("a"), "a", CancellationToken.None);
        File.SetLastAccessTimeUtc(a!, DateTime.UtcNow.AddHours(-3));
        var b = await cache.GetFileAsync(Url("b"), "b", CancellationToken.None);
        File.SetLastAccessTimeUtc(b!, DateTime.UtcNow.AddHours(-2));
        var c = await cache.GetFileAsync(Url("c"), "c", CancellationToken.None);
        File.SetLastAccessTimeUtc(c!, DateTime.UtcNow.AddHours(-1));
        await cache.GetFileAsync(Url("d"), "d", CancellationToken.None); // 4000 > 3500 → evict down to ≤ 3150

        Assert.False(File.Exists(a));
        Assert.True(File.Exists(b));
        Assert.True(File.Exists(c));
    }
}
