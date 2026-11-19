using Matinee.Core.Playback;

namespace Matinee.Core.Tests;

public class PlayerStateTests
{
    private static PlaybackSource Source(TimeSpan runtime) =>
        new("i", "ms", new Uri("http://fake/stream"), new Dictionary<string, string>(), null, runtime, [], [], []);

    [Theory]
    [InlineData(10, 5, 10)]
    [InlineData(null, 5, 5)]
    [InlineData(null, 0, null)]
    public void KnownDurationPrefersPlayerThenPositiveRuntime(int? playerMinutes, int runtimeMinutes, int? expectedMinutes)
    {
        var state = PlayerState.Initial with { Duration = playerMinutes is { } p ? TimeSpan.FromMinutes(p) : null };
        var expected = expectedMinutes is { } e ? TimeSpan.FromMinutes(e) : (TimeSpan?)null;
        Assert.Equal(expected, state.KnownDuration(Source(TimeSpan.FromMinutes(runtimeMinutes))));
    }
}
