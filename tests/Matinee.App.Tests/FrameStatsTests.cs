using Matinee.App.Diagnostics;

namespace Matinee.App.Tests;

public class FrameStatsTests
{
    private static IEnumerable<TimeSpan> Ms(int count, double ms) => Enumerable.Repeat(TimeSpan.FromMilliseconds(ms), count);

    [Fact]
    public void SummarizesPercentilesAndHitches()
    {
        var intervals = Ms(90, 16).Concat(Ms(14, 30)).Concat(Ms(1, 80)).Reverse().ToList();

        var summary = FrameStats.Summarize(intervals);

        Assert.Equal(new FrameSummary(105, 16, 30, 80, 1), summary);
    }

    [Fact]
    public void EmptyIsZero() => Assert.Equal(new FrameSummary(0, 0, 0, 0, 0), FrameStats.Summarize([]));
}
