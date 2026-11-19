namespace Matinee.Mpv;

/// <summary>
/// Coalesces state-change posts from mpv's event thread. At most one post is in flight, and it delivers the latest
/// state when it runs. Position-only changes (every frame while playing) post at most once per <c>interval</c>; one
/// that comes sooner isn't dropped: a single trailing post is scheduled for when the interval ends, so the last of a
/// few quick seeks always reaches subscribers.
/// </summary>
internal sealed class PostThrottle(Action<Action> post, TimeProvider time, TimeSpan interval)
{
    private readonly Lock _gate = new();
    private Action? _latest;
    private bool _pending;
    private long? _lastPost;
    private ITimer? _trailing;

    /// <summary>Delivers <paramref name="deliver"/> through <c>post</c> now, unless a post is pending or a position-only
    /// signal came within <c>interval</c> of the last post; then one trailing post is scheduled for when the interval
    /// ends, delivering the latest state.</summary>
    public void Signal(bool positionOnly, Action deliver)
    {
        lock (_gate)
        {
            _latest = deliver;
            if (_pending) return; // the post in flight delivers the latest when it runs
            if (positionOnly && _lastPost is { } last && time.GetElapsedTime(last) is var since && since < interval)
            {
                _trailing ??= time.CreateTimer(_ => Trail(), null, interval - since, Timeout.InfiniteTimeSpan);
                return;
            }
            BeginPost();
        }
        post(Deliver);
    }

    private void Trail()
    {
        lock (_gate)
        {
            _trailing?.Dispose();
            _trailing = null;
            if (_pending) return;
            BeginPost();
        }
        post(Deliver);
    }

    // Under the gate. A post going out now covers what a scheduled trailing post would have delivered.
    private void BeginPost()
    {
        _pending = true;
        _lastPost = time.GetTimestamp();
        _trailing?.Dispose();
        _trailing = null;
    }

    private void Deliver()
    {
        Action? deliver;
        lock (_gate)
        {
            _pending = false;
            deliver = _latest;
        }
        deliver?.Invoke();
    }
}
