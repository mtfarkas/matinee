using Matinee.Core.Playback;
using Matinee.Core.Trickplay;

namespace Matinee.Core.Tests.Trickplay;

public class CoarseScheduleTests
{
    [Fact]
    public void ScheduleHas120ForAFilm()
    {
        var duration = TimeSpan.FromHours(2);

        var positions = CoarseSchedule.Positions(duration);

        Assert.Equal(120, positions.Count);
        Assert.Equal(120, positions.Distinct().Count());
        Assert.All(positions, p => Assert.InRange(p, TimeSpan.Zero, duration));
    }

    [Fact]
    public void ShortFileRespectsMinSpacing() => Assert.Equal(9, CoarseSchedule.Positions(TimeSpan.FromSeconds(95)).Count);

    [Fact]
    public void TinyFileStillGetsOne() =>
        Assert.Equal([TimeSpan.FromSeconds(2)], CoarseSchedule.Positions(TimeSpan.FromSeconds(4)));

    [Fact]
    public void FirstVisitsSpreadAcrossTheFile()
    {
        var duration = TimeSpan.FromHours(2);
        var quarter = duration / 4;

        var first = CoarseSchedule.Positions(duration).Take(7).ToList();

        for (var q = 0; q < 4; q++)
            Assert.Contains(first, p => p >= quarter * q && p < quarter * (q + 1));
    }

    [Fact]
    public void PositionsAreSlotCentres()
    {
        var positions = CoarseSchedule.Positions(TimeSpan.FromSeconds(100), target: 4, minSpacing: TimeSpan.FromSeconds(10));

        Assert.Equal(
            new[] { 12.5, 37.5, 62.5, 87.5 }.Select(TimeSpan.FromSeconds).ToHashSet(),
            positions.ToHashSet());
    }

    [Fact]
    public void ZeroDurationGivesNothing() => Assert.Empty(CoarseSchedule.Positions(TimeSpan.Zero));
}

public class TrickplayGateTests
{
    private static readonly TimeSpan Threshold = TimeSpan.FromSeconds(20);
    private static readonly PlayerState Playing = PlayerState.Initial with { IsPaused = false };

    [Fact]
    public void GateRules()
    {
        Assert.False(TrickplayGate.IsHealthy(Playing with { IsBuffering = true, BufferedAhead = TimeSpan.FromMinutes(1) }, true, Threshold));
        Assert.True(TrickplayGate.IsHealthy(Playing with { IsPaused = true }, false, Threshold));
        Assert.True(TrickplayGate.IsHealthy(Playing with { BufferedAhead = TimeSpan.FromSeconds(25) }, false, Threshold));
        Assert.True(TrickplayGate.IsHealthy(Playing with { BufferedAhead = TimeSpan.FromSeconds(5) }, true, Threshold));
        Assert.False(TrickplayGate.IsHealthy(Playing with { BufferedAhead = TimeSpan.FromSeconds(5) }, false, Threshold));
        Assert.False(TrickplayGate.IsHealthy(Playing with { BufferedAhead = null }, false, Threshold));
    }
}

public class FrameStoreTests
{
    private static VideoFrame Frame(double seconds, int bytes = 100) =>
        new(TimeSpan.FromSeconds(seconds), 10, 10, 40, new byte[bytes]);

    [Fact]
    public void NearestPicksClosest()
    {
        var store = new FrameStore(10_000);
        store.Add(Frame(10), coarse: true);
        store.Add(Frame(60), coarse: true);
        store.Add(Frame(100), coarse: false);

        Assert.Equal(TimeSpan.FromSeconds(60), store.Nearest(TimeSpan.FromSeconds(70))!.Position);
        Assert.Equal(TimeSpan.FromSeconds(100), store.Nearest(TimeSpan.FromSeconds(90))!.Position);
        Assert.Equal(TimeSpan.FromSeconds(10), store.Nearest(TimeSpan.Zero)!.Position);
    }

    [Fact]
    public void NearestIgnoresFramesBeyondTheLimit()
    {
        var store = new FrameStore(10_000);
        store.Add(Frame(10), coarse: true);

        Assert.Equal(TimeSpan.FromSeconds(10), store.Nearest(TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(30))!.Position);
        Assert.Null(store.Nearest(TimeSpan.FromSeconds(41), TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void NearestOnEmptyIsNull() => Assert.Null(new FrameStore(1000).Nearest(TimeSpan.FromSeconds(5)));

    [Fact]
    public void EvictsHoverBeforeCoarse()
    {
        var store = new FrameStore(300); // fits 3 frames of 100 bytes
        store.Add(Frame(1), coarse: true);
        store.Add(Frame(2), coarse: false);
        store.Add(Frame(3), coarse: true);
        store.Add(Frame(4), coarse: false);

        Assert.Equal(300, store.Bytes);
        Assert.Equal(TimeSpan.FromSeconds(1), store.Nearest(TimeSpan.FromSeconds(1))!.Position);
        Assert.Equal(TimeSpan.FromSeconds(3), store.Nearest(TimeSpan.FromSeconds(3))!.Position);
        Assert.Equal(TimeSpan.FromSeconds(4), store.Nearest(TimeSpan.FromSeconds(4))!.Position);
        Assert.NotEqual(TimeSpan.FromSeconds(2), store.Nearest(TimeSpan.FromSeconds(2))!.Position); // the oldest hover frame went
    }

    [Fact]
    public void SamePositionReplacesTheFrame()
    {
        var store = new FrameStore(10_000);
        store.Add(Frame(5), coarse: false);
        store.Add(Frame(5, 200), coarse: true);

        Assert.Equal(200, store.Bytes);
    }

    [Fact]
    public void HasNearChecksDistance()
    {
        var store = new FrameStore(10_000);
        store.Add(Frame(60), coarse: true);

        Assert.True(store.Has(TimeSpan.FromSeconds(60)));
        Assert.False(store.Has(TimeSpan.FromSeconds(61)));
    }
}

public class ReadBudgetTests
{
    private const long MB = 1024 * 1024;

    private static int AllowedAfter(long bytesPerFrame)
    {
        var budget = new ReadBudget(300 * MB, minFrames: 30, targetFrames: 120);
        for (var i = 0; i < 3; i++) budget.Record(bytesPerFrame);
        return budget.Allowed;
    }

    [Fact]
    public void BudgetLowersAllowedForExpensiveFrames()
    {
        Assert.Equal(60, AllowedAfter(5 * MB));
        Assert.Equal(30, AllowedAfter(20 * MB));
        Assert.Equal(120, AllowedAfter(7 * MB / 10));
    }

    [Fact]
    public void TargetUntilThreeSamples()
    {
        var budget = new ReadBudget(300 * MB, 30, 120);
        budget.Record(100 * MB);
        budget.Record(100 * MB);

        Assert.Equal(120, budget.Allowed);
    }
}
