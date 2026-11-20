using System.Collections.Concurrent;
using System.Diagnostics;
using Matinee.App.Playback;
using Matinee.Core.Playback;
using Matinee.Core.Trickplay;
using Matinee.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class TrickplayServiceTests : IAsyncDisposable
{
    private static readonly TimeSpan Film = TimeSpan.FromHours(2);
    private static readonly PlayerState Healthy = PlayerState.Initial with { IsPaused = false, BufferedAhead = TimeSpan.FromSeconds(60) };
    private readonly FakeTimeProvider _time = new();
    private readonly FakePlayer _player = new();
    private readonly FakeSource _source;
    private readonly List<(VideoFrame Frame, bool Exact)> _ready = [];
    private int _failures;
    private volatile bool _cacheFull;
    private TrickplayService? _service;

    public TrickplayServiceTests() => _source = new FakeSource(_time);

    public async ValueTask DisposeAsync()
    {
        if (_service is not null) await _service.DisposeAsync();
    }

    /// <summary>Answers each request when the test says so (or at once when <see cref="Auto"/>), optionally taking
    /// fake time and reporting a read size.</summary>
    private sealed class FakeSource(FakeTimeProvider time) : IFrameSource
    {
        public Task OpenAsync(CancellationToken ct) => Task.CompletedTask;
        private readonly ConcurrentDictionary<TimeSpan, TaskCompletionSource<VideoFrame>> _pending = new();
        public ConcurrentQueue<TimeSpan> Requests { get; } = new();
        public bool Auto { get; set; }
        public TimeSpan TakesFakeTime { get; set; }
        public long ReadBytes { get; set; } = 1_000_000;
        public Exception? Throws { get; set; }
        public bool Disposed { get; private set; }
        public long LastReadBytes => ReadBytes;

        public Task<VideoFrame> GetAsync(TimeSpan position, CancellationToken ct)
        {
            Requests.Enqueue(position);
            if (Throws is not null) return Task.FromException<VideoFrame>(Throws);
            if (Auto)
            {
                time.Advance(TakesFakeTime);
                return Task.FromResult(Frame(position));
            }
            var tcs = _pending.GetOrAdd(position, _ => new TaskCompletionSource<VideoFrame>(TaskCreationOptions.RunContinuationsAsynchronously));
            ct.Register(() => tcs.TrySetCanceled(ct));
            return tcs.Task;
        }

        public void Complete(TimeSpan position) => _pending[position].TrySetResult(Frame(position));

        public static VideoFrame Frame(TimeSpan position) => new(position, 4, 2, 16, new byte[32]);

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private TrickplayService Start(bool coarse = true)
    {
        _service = new TrickplayService(_source, Film, _player, _time, a => a(), coarse, _ => _cacheFull);
        _service.FrameReady += (frame, exact) =>
        {
            lock (_ready) _ready.Add((frame, exact));
        };
        _service.Failed += () => Interlocked.Increment(ref _failures);
        _service.Start();
        return _service;
    }

    private static async Task Eventually(Func<bool> condition, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > TimeSpan.FromSeconds(10)) Assert.Fail($"Timed out waiting for {what}");
            await Task.Delay(10);
        }
    }

    /// <summary>Gives the service's loop a moment to (wrongly) do something.</summary>
    private static Task Settle() => Task.Delay(150);

    private void Hover(TimeSpan? position)
    {
        _service!.Hover(position);
        _time.Advance(TimeSpan.FromMilliseconds(100)); // the debounce
    }

    [Fact]
    public async Task CoarsePassWaitsForHealthyPlayback()
    {
        _player.Emit(Healthy with { IsBuffering = true });
        Start();
        await Settle();
        Assert.Empty(_source.Requests);

        _source.Auto = true;
        _player.Emit(Healthy);

        await Eventually(() => _source.Requests.Count >= 5, "coarse grabs");
        Assert.Equal(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(30), _source.Requests.First()); // the middle slot first
    }

    [Fact]
    public async Task CoarsePassPausesWhenBufferRunsLow()
    {
        _player.Emit(Healthy);
        Start();
        await Eventually(() => _source.Requests.Count == 1, "first grab");
        var first = _source.Requests.Single();

        _player.Emit(Healthy with { BufferedAhead = TimeSpan.FromSeconds(5) });
        _source.Complete(first);
        await Settle();
        Assert.Single(_source.Requests);

        _cacheFull = true;
        _player.Emit(Healthy with { BufferedAhead = TimeSpan.FromSeconds(5) });
        await Eventually(() => _source.Requests.Count == 2, "grabbing again once the cache is full");
    }

    [Fact]
    public async Task HoverJumpsTheQueue()
    {
        _player.Emit(Healthy);
        Start();
        await Eventually(() => _source.Requests.Count == 1, "first coarse grab");

        Hover(TimeSpan.FromMinutes(10));
        _source.Complete(_source.Requests.Single());

        await Eventually(() => _source.Requests.Count == 2, "the hover grab");
        Assert.Equal(TimeSpan.FromMinutes(10), _source.Requests.Last());
    }

    [Fact]
    public async Task StaleHoverResultNeverReplacesPreview()
    {
        Start(coarse: false);
        var a = TimeSpan.FromMinutes(5);
        var b = TimeSpan.FromMinutes(50);

        Hover(a);
        await Eventually(() => _source.Requests.Contains(a), "grab A");
        Hover(b);
        _source.Complete(a);
        await Eventually(() => _source.Requests.Contains(b), "grab B");
        Assert.DoesNotContain(_ready, r => r.Exact && r.Frame.Position == a);
        Assert.Null(_service!.Nearest(b)); // A is kept, but 45 minutes away is not "nearby"
        Assert.Equal(a, _service.Nearest(a + TimeSpan.FromSeconds(30))!.Position);

        _source.Complete(b);
        await Eventually(() => _ready.Any(r => r.Exact && r.Frame.Position == b), "B shown as exact");
    }

    [Fact]
    public async Task HoverOffCancelsTheRequest()
    {
        Start(coarse: false);

        _service!.Hover(TimeSpan.FromMinutes(5));
        _service.Hover(null);
        _time.Advance(TimeSpan.FromMilliseconds(200));
        await Settle();

        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task SlowFrameStopsCoarsePass()
    {
        _source.Auto = true;
        _source.TakesFakeTime = TimeSpan.FromSeconds(2);
        _player.Emit(Healthy);
        Start();
        await Eventually(() => _source.Requests.Count >= 1, "first grab");
        await Settle();
        Assert.Single(_source.Requests);

        Hover(TimeSpan.FromMinutes(7));
        await Eventually(() => _source.Requests.Count == 2, "hover still served");
    }

    [Fact]
    public async Task ExpensiveFramesLowerTheFrameCount()
    {
        _source.Auto = true;
        _source.ReadBytes = 20L * 1024 * 1024;
        _player.Emit(Healthy);
        Start();

        await Eventually(() => _source.Requests.Count >= 30, "30 coarse grabs");
        await Settle();
        Assert.Equal(30, _source.Requests.Count);
    }

    [Fact]
    public async Task UnknownReadSizeCountsAsOneMegabyte()
    {
        _source.Auto = true;
        _source.ReadBytes = -1;
        _player.Emit(Healthy);
        Start();

        await Eventually(() => _source.Requests.Count >= 120, "every coarse slot");
        await Settle();
        Assert.Equal(120, _source.Requests.Count);
    }

    [Fact]
    public async Task SourceFailureTurnsPreviewsOff()
    {
        _source.Throws = new InvalidOperationException("mpv died");
        _player.Emit(Healthy);
        Start();

        await Eventually(() => _failures == 1, "failure reported");
        var requests = _source.Requests.Count;
        Hover(TimeSpan.FromMinutes(3));
        await Settle();

        Assert.Equal(requests, _source.Requests.Count);
        Assert.Equal(1, _failures);
    }

    [Fact]
    public async Task CloseWhileGrabbingDisposesSourceAndPostsNothing()
    {
        Start(coarse: false);
        Hover(TimeSpan.FromMinutes(5));
        await Eventually(() => _source.Requests.Count == 1, "grab started");

        await _service!.DisposeAsync();
        _service = null;

        Assert.True(_source.Disposed);
        Assert.Empty(_ready);
        Assert.Equal(0, _failures);
    }

    [Fact]
    public async Task HoverMovedBeforeTheFramePostsIsNotExact()
    {
        var queued = new ConcurrentQueue<Action>();
        _service = new TrickplayService(_source, Film, _player, _time, queued.Enqueue, coarsePass: false);
        _service.FrameReady += (frame, exact) =>
        {
            lock (_ready) _ready.Add((frame, exact));
        };
        _service.Start();
        var a = TimeSpan.FromMinutes(5);

        Hover(a);
        await Eventually(() => _source.Requests.Contains(a), "grab A");
        _source.Complete(a);
        await Eventually(() => !queued.IsEmpty, "A's frame queued for the UI thread");
        _service.Hover(TimeSpan.FromMinutes(50)); // the pointer moves before the UI thread runs the post
        while (queued.TryDequeue(out var action)) action();

        Assert.DoesNotContain(_ready, r => r.Exact);
    }

    [Fact]
    public async Task UnknownReadSizeUsesTheBitrateEstimate()
    {
        _source.Auto = true;
        _source.ReadBytes = -1;
        _player.Emit(Healthy);
        _service = new TrickplayService(_source, Film, _player, _time, a => a(), coarsePass: true,
            estimatedFrameBytes: 20L * 1024 * 1024); // e.g. an 80 Mbit/s remux, 2 s of it per keyframe seek
        _service.Start();

        await Eventually(() => _source.Requests.Count >= 30, "30 coarse grabs");
        await Settle();
        Assert.Equal(30, _source.Requests.Count);
    }

    [Fact]
    public async Task OnlyAFrameCloseToTheHoverIsOfferedAsNearby()
    {
        Start(coarse: false);
        var intro = TimeSpan.FromSeconds(40);
        Hover(intro);
        await Eventually(() => _source.Requests.Contains(intro), "the intro grab");
        _source.Complete(intro);
        await Eventually(() => _ready.Any(r => r.Frame.Position == intro), "the intro frame");

        // A two-hour film: background frames are a minute apart, so a minute away still counts as close.
        Assert.Equal(intro, _service!.Nearest(intro + TimeSpan.FromSeconds(60))!.Position);
        Assert.Null(_service.Nearest(intro + TimeSpan.FromSeconds(61)));
        Assert.Null(_service.Nearest(TimeSpan.FromMinutes(60))); // the middle of the film never shows the intro
    }
}
