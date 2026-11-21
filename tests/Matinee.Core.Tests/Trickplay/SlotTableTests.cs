using Matinee.Core.Trickplay;

namespace Matinee.Core.Tests.Trickplay;

public class SlotTableTests
{
    private static readonly PreviewSlots Episode = new(TimeSpan.FromMinutes(24), TimeSpan.FromSeconds(10)); // 144 slots

    private static List<int> Take(SlotTable table, int count, bool canFill = true, bool canHover = true)
    {
        var taken = new List<int>();
        for (var i = 0; i < count && table.Next(canFill, canHover) is { } next; i++) taken.Add(next);
        return taken;
    }

    [Fact]
    public void FillGoesInHalvingOrder()
    {
        var table = new SlotTable(Episode);
        Assert.Equal(Episode.FillOrder().Take(3), Take(table, 3));
    }

    [Fact]
    public void HoverAndNeighboursComeFirst()
    {
        var table = new SlotTable(Episode);
        table.SetHover(10);

        var taken = Take(table, 3 + 5);

        Assert.Equal([10, 9, 11], taken.Take(3));
        Assert.Equal(Episode.FillOrder().Where(i => i is < 9 or > 11).Take(5), taken.Skip(3));
    }

    /// <summary>Previews item 6: server tiles take a neighbour only when it's on the hovered slot's sheet.</summary>
    [Fact]
    public void NeighboursTheFilterRefusesAreSkipped()
    {
        // Sheets of 10 slots: slot 10 starts the second sheet, so 9 is on another one.
        var table = new SlotTable(Episode, neighbour: (hovered, other) => hovered / 10 == other / 10);
        table.SetHover(10);

        Assert.Equal([10, 11], Take(table, 3, canFill: false));
    }

    [Fact]
    public void NewHoverReplacesTheOldQueue()
    {
        var table = new SlotTable(Episode);
        table.SetHover(10);
        Assert.Equal(10, table.Next(true, true)); // in flight

        table.SetHover(50);
        Assert.Equal([50, 49, 51], Take(table, 3));

        table.Completed(10, succeeded: true);
        Assert.True(table.IsReady(10));
    }

    [Fact]
    public void HoverOnTheFirstOrLastSlotHasOneNeighbour()
    {
        var table = new SlotTable(Episode);
        table.SetHover(0);
        Assert.Equal([0, 1], Take(table, 2, canFill: false));
        table.SetHover(143);
        Assert.Equal([143, 142], Take(table, 3, canFill: false));
    }

    [Fact]
    public void NoHoverGrabWhileStalled()
    {
        var table = new SlotTable(Episode);
        table.SetHover(10);

        Assert.Null(table.Next(canFill: false, canHover: false));
        Assert.Equal(10, table.Next(canFill: false, canHover: true));
    }

    [Fact]
    public void FillWaitsForTheGate() => Assert.Null(new SlotTable(Episode).Next(canFill: false, canHover: true));

    [Fact]
    public void LeavingTheBarDropsTheHoverQueue()
    {
        var table = new SlotTable(Episode);
        table.SetHover(10);
        table.SetHover(null);
        Assert.Null(table.Next(canFill: false, canHover: true));
    }

    [Fact]
    public void FailedSlotIsRetriedOnceAfterTheFill()
    {
        var table = new SlotTable(new PreviewSlots(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10))); // 3 slots
        var first = table.Next(true, true)!.Value;
        table.Completed(first, succeeded: false);
        foreach (var other in Take(table, 2)) table.Completed(other, succeeded: true);

        Assert.Equal(first, table.Next(true, true));
        table.Completed(first, succeeded: false);

        Assert.True(table.IsFailedForGood(first));
        Assert.Null(table.Next(true, true));
    }

    [Fact]
    public void RetryWaitsForTheFillGate()
    {
        var table = new SlotTable(new PreviewSlots(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10))); // 1 slot
        table.Completed(table.Next(true, true)!.Value, succeeded: false);
        Assert.Null(table.Next(canFill: false, canHover: true));
        Assert.Equal(0, table.Next(canFill: true, canHover: true));
    }

    [Fact]
    public void HoverOnAFailedSlotDoesNotRequeueIt()
    {
        var table = new SlotTable(new PreviewSlots(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)));
        table.Completed(table.Next(true, true)!.Value, succeeded: false);
        table.Completed(table.Next(true, true)!.Value, succeeded: false);

        table.SetHover(0);

        Assert.Null(table.Next(true, true));
    }

    [Fact]
    public void ReadySlotsAreNeverGrabbed()
    {
        var table = new SlotTable(Episode);
        for (var i = 0; i < Episode.Count; i++) table.MarkReady(i);
        table.SetHover(10);

        Assert.Equal(0, table.MissingCount);
        Assert.Null(table.Next(true, true));
    }

    [Fact]
    public void MissingCountFollowsTheSlots()
    {
        var table = new SlotTable(Episode);
        Assert.Equal(144, table.MissingCount);
        table.MarkReady(3);
        var next = table.Next(true, true)!.Value;
        table.Completed(next, succeeded: true);
        Assert.Equal(142, table.MissingCount);
    }
}
