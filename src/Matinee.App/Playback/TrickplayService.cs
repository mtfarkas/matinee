using Matinee.Core.Playback;
using Matinee.Core.Trickplay;

namespace Matinee.App.Playback;

/// <summary>Where preview frames come from: the hidden mpv, or the server's trickplay tiles.</summary>
public interface IFrameSource : IAsyncDisposable
{
    /// <summary>Gets ready to grab (the hidden mpv opens the stream), so the first hover doesn't wait for it. A failure
    /// here means previews can't work for this video.</summary>
    Task OpenAsync(CancellationToken ct);

    Task<VideoFrame> GetAsync(TimeSpan position, CancellationToken ct);

    /// <summary>What the last frame cost to read, in bytes; -1 when unknown.</summary>
    long LastReadBytes { get; }
}

/// <summary>
/// Seek-bar previews for one video. A coarse background pass (about 120 frames, filled in by halving) runs only while
/// playback has buffer to spare and stops early when frames turn out expensive (a read budget of about 300 MB) or slow
/// (over 1.5 s each). Hovering asks for the exact spot after a 100 ms rest, ahead of the coarse pass; only the newest
/// hover is ever shown as exact. Any source failure turns previews off for this video. Grabs run one at a time.
/// </summary>
public sealed class TrickplayService : IAsyncDisposable
{
    private const long FrameBudgetBytes = 40L * 1024 * 1024, ReadBudgetBytes = 300L * 1024 * 1024, UnknownReadBytes = 1024 * 1024;
    private const int MinCoarseFrames = 30, CoarseFrames = 120;
    private static readonly TimeSpan MinNearby = TimeSpan.FromSeconds(30);
    private readonly TimeSpan _nearby;
    private static readonly TimeSpan BufferThreshold = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SlowFrame = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan HoverDebounce = TimeSpan.FromMilliseconds(100);

    private readonly IFrameSource _source;
    private readonly TimeSpan _duration;
    private readonly IPlayer _player;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly bool _coarsePass;
    private readonly Func<PlayerState, bool>? _cacheFull;
    private readonly Action<Exception>? _log;
    private readonly long _estimatedFrameBytes;
    private readonly FrameStore _store = new(FrameBudgetBytes);
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly Lock _gate = new();
    private Task? _loop;
    private ITimer? _debounce;
    private long _hoverId;
    private (TimeSpan Position, long Id)? _readyHover;
    private int _disposed;

    /// <param name="cacheFull">Whether the player's cache can hold no more (a high-bitrate file may never reach the
    /// buffer threshold); null means never.</param>
    /// <param name="estimatedFrameBytes">What one frame is assumed to cost when the source can't say (the hidden mpv
    /// can't); 1 MB when null.</param>
    public TrickplayService(IFrameSource source, TimeSpan duration, IPlayer player, TimeProvider time, Action<Action> post,
        bool coarsePass, Func<PlayerState, bool>? cacheFull = null, Action<Exception>? log = null, long? estimatedFrameBytes = null)
    {
        _source = source;
        _duration = duration;
        _player = player;
        _time = time;
        _post = post;
        _coarsePass = coarsePass;
        _cacheFull = cacheFull;
        _log = log;
        _estimatedFrameBytes = estimatedFrameBytes ?? UnknownReadBytes;
        _nearby = duration / CoarseFrames > MinNearby ? duration / CoarseFrames : MinNearby;
        player.StateChanged += OnPlayerState;
    }

    /// <summary>A frame arrived; <c>exact</c> when it's the answer to the newest hover. Posted.</summary>
    public event Action<VideoFrame, bool>? FrameReady;

    /// <summary>Previews stopped for this video (the source failed). Posted, once.</summary>
    public event Action? Failed;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    /// <summary>The pointer rests over <paramref name="position"/> (null: it left the bar). Only the newest request
    /// counts.</summary>
    public void Hover(TimeSpan? position)
    {
        lock (_gate)
        {
            var id = ++_hoverId;
            _readyHover = null;
            _debounce?.Dispose();
            _debounce = null;
            if (position is not { } at) return;
            _debounce = _time.CreateTimer(_ =>
            {
                lock (_gate)
                {
                    if (id != _hoverId) return;
                    _readyHover = (at, id);
                }
                Wake();
            }, null, HoverDebounce, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>The closest frame made so far, or null when none is close: a frame from another part of the video
    /// (the intro, while hovering the middle) would be shown as if it were this spot. Close means within one gap of
    /// the background pass (the duration / 120), and never less than 30 s.</summary>
    public VideoFrame? Nearest(TimeSpan position) => _store.Nearest(position, _nearby);

    private bool IsNewestHover(long id)
    {
        lock (_gate) return id == _hoverId;
    }

    private void OnPlayerState(PlayerState state) => Wake();

    private void Wake()
    {
        if (_wake.CurrentCount == 0) _wake.Release();
    }

    private bool PlaybackHasRoom()
    {
        var state = _player.State;
        return TrickplayGate.IsHealthy(state, _cacheFull?.Invoke(state) ?? false, BufferThreshold);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var schedule = _coarsePass ? CoarseSchedule.Positions(_duration) : [];
        var budget = new ReadBudget(ReadBudgetBytes, MinCoarseFrames, schedule.Count);
        var coarseOn = schedule.Count > 0;
        var next = 0;
        var made = 0;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                (TimeSpan Position, long Id)? hover;
                lock (_gate)
                {
                    hover = _readyHover;
                    _readyHover = null;
                }
                if (hover is { } h)
                {
                    var frame = await _source.GetAsync(h.Position, ct).ConfigureAwait(false);
                    _store.Add(frame, coarse: false);
                    // Judged when the post runs, not now: the pointer may move before the UI thread gets to it.
                    Post(() => FrameReady?.Invoke(frame, IsNewestHover(h.Id)));
                    continue;
                }

                if (coarseOn && made < budget.Allowed && PlaybackHasRoom())
                {
                    while (next < schedule.Count && _store.Has(schedule[next])) next++;
                    if (next >= schedule.Count)
                    {
                        coarseOn = false;
                        continue;
                    }
                    var started = _time.GetTimestamp();
                    var frame = await _source.GetAsync(schedule[next++], ct).ConfigureAwait(false);
                    var took = _time.GetElapsedTime(started);
                    _store.Add(frame, coarse: true);
                    made++;
                    budget.Record(_source.LastReadBytes is >= 0 and var bytes ? bytes : _estimatedFrameBytes);
                    if (took > SlowFrame) coarseOn = false; // this file is too heavy to walk; hover still works
                    Post(() => FrameReady?.Invoke(frame, false));
                    continue;
                }

                await _wake.WaitAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            _log?.Invoke(e);
            Post(() => Failed?.Invoke());
        }
    }

    private void Post(Action action) => _post(() =>
    {
        if (Volatile.Read(ref _disposed) == 0) action();
    });

    /// <summary>Stops the loop (a grab in flight is cancelled), then disposes the source. Nothing is posted after this
    /// returns. Idempotent.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _player.StateChanged -= OnPlayerState;
        lock (_gate)
        {
            _debounce?.Dispose();
            _hoverId++;
        }
        _cts.Cancel();
        // The source first: disposing it fails a grab in flight, which ends the loop.
        await _source.DisposeAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            try
            {
                await _loop.WaitAsync(LoopStopTimeout).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or TimeoutException or ObjectDisposedException)
            {
                // A source that ignores cancellation can't hold this up; nothing it returns is posted.
            }
        }
    }

    private static readonly TimeSpan LoopStopTimeout = TimeSpan.FromSeconds(5);
}
