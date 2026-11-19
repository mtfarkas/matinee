using Microsoft.Extensions.Time.Testing;

namespace Matinee.Mpv.Tests;

public sealed class PostThrottleTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private readonly FakeTimeProvider _time = new();
    private readonly List<string> _delivered = [];

    private PostThrottle Create() => new(action => action(), _time, Interval);

    [Fact]
    public void QuickPositionSignalsEndWithATrailingPost()
    {
        // Two quick seeks while paused: the second position must still reach subscribers.
        var throttle = Create();

        throttle.Signal(positionOnly: true, () => _delivered.Add("first"));
        _time.Advance(TimeSpan.FromMilliseconds(50));
        throttle.Signal(positionOnly: true, () => _delivered.Add("second"));
        Assert.Equal(["first"], _delivered);

        _time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(["first", "second"], _delivered);

        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(["first", "second"], _delivered);
    }

    [Fact]
    public void NonPositionSignalPostsAtOnce()
    {
        var throttle = Create();

        throttle.Signal(positionOnly: true, () => _delivered.Add("position"));
        _time.Advance(TimeSpan.FromMilliseconds(50));
        throttle.Signal(positionOnly: false, () => _delivered.Add("paused"));

        Assert.Equal(["position", "paused"], _delivered);
    }
}
