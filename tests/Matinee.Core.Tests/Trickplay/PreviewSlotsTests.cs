using Matinee.Core.Playback;
using Matinee.Core.Trickplay;

namespace Matinee.Core.Tests.Trickplay;

public class PreviewSlotsTests
{
    private static readonly TimeSpan Ten = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 1)]
    [InlineData(10, 1)]
    [InlineData(10.001, 2)]
    [InlineData(1440, 144)]
    public void CountCoversTheVideo(double seconds, int expected) =>
        Assert.Equal(expected, new PreviewSlots(TimeSpan.FromSeconds(seconds), Ten).Count);

    [Fact]
    public void NonPositiveIntervalHasNoSlots() => Assert.Equal(0, new PreviewSlots(TimeSpan.FromMinutes(5), TimeSpan.Zero).Count);

    [Fact]
    public void IndexOfClampsAndMiddleSitsInTheSlot()
    {
        var slots = new PreviewSlots(TimeSpan.FromSeconds(25), Ten);
        Assert.Equal(0, slots.IndexOf(TimeSpan.Zero));
        Assert.Equal(1, slots.IndexOf(TimeSpan.FromSeconds(19.9)));
        Assert.Equal(2, slots.IndexOf(TimeSpan.FromSeconds(99)));
        Assert.Equal(0, slots.IndexOf(TimeSpan.FromSeconds(-1)));
        Assert.Equal(TimeSpan.FromSeconds(5), slots.Middle(0));
        Assert.Equal(TimeSpan.FromSeconds(22.5), slots.Middle(2)); // the last, shorter slot
    }

    [Fact]
    public void ZeroDurationHasNoSlots()
    {
        var slots = new PreviewSlots(TimeSpan.Zero, Ten);
        Assert.Equal(-1, slots.IndexOf(TimeSpan.Zero));
        Assert.Empty(slots.FillOrder());
    }

    [Fact]
    public void FillOrderVisitsEverySlotOnceStartingInTheMiddle()
    {
        var order = new PreviewSlots(TimeSpan.FromSeconds(1440), Ten).FillOrder();
        Assert.Equal(Enumerable.Range(0, 144), order.Order());
        Assert.Equal(72, order[0]);
    }

    private static readonly TimeSpan Episode = TimeSpan.FromMinutes(24);

    private static PlayerState State(bool buffering = false, bool paused = false, double? ahead = null, double? until = null) =>
        PlayerState.Initial with
        {
            IsBuffering = buffering,
            IsPaused = paused,
            BufferedAhead = ahead is { } a ? TimeSpan.FromSeconds(a) : null,
            BufferedUntil = until is { } u ? TimeSpan.FromSeconds(u) : null,
        };

    public static TheoryData<PlayerState, bool, bool> FillCases => new()
    {
        { State(buffering: true, paused: true, ahead: 60), true, false },
        { State(paused: true), false, true },
        { State(ahead: 10), false, true },
        { State(ahead: 9), false, false },
        { State(ahead: 9), true, true },
        { State(ahead: 3, until: Episode.TotalSeconds - 0.5), false, true },
        { State(), false, false },
    };

    [Theory]
    [MemberData(nameof(FillCases))]
    public void FillRunsOnlyWhenPlaybackHasRoom(PlayerState state, bool cacheFull, bool expected) =>
        Assert.Equal(expected, PreviewGate.CanFill(state, cacheFull, Episode));

    [Fact]
    public void HoverWaitsOnlyForAStall()
    {
        Assert.False(PreviewGate.CanHover(State(buffering: true)));
        Assert.True(PreviewGate.CanHover(State(ahead: 1)));
        Assert.True(PreviewGate.CanHover(State()));
    }
}
