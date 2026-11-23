using Matinee.Core.Playback;

namespace Matinee.Core.Tests;

public class PlayQueueTests
{
    private static MediaItem Ep(string id, int season, int number, SpecialPlacement? placement = null) =>
        new(id, id, MediaItemKind.Episode, "s", "Show", season, number, null, null, false, Placement: placement);

    private static readonly MediaItem S1E1 = Ep("1x1", 1, 1), S1E2 = Ep("1x2", 1, 2), S2E1 = Ep("2x1", 2, 1);
    private static readonly MediaItem Placed = Ep("0x1", 0, 1, new SpecialPlacement(2, null, 1)); // before S2E1
    private static readonly MediaItem Unplaced = Ep("0x2", 0, 2);
    private static readonly IReadOnlyList<MediaItem> All = [S2E1, Unplaced, S1E2, Placed, S1E1];

    private static IEnumerable<string> Ids(PlayQueue q) => q.Items.Select(i => i.Id);

    [Fact]
    public void SeriesIsAiredOrderWithoutUnplacedSpecials() =>
        Assert.Equal(["1x1", "1x2", "0x1", "2x1"], Ids(PlayQueue.Series(All, shuffle: false)));

    [Fact]
    public void SeasonIsThatSeasonInAiredOrder() =>
        Assert.Equal(["0x1", "2x1"], Ids(PlayQueue.Season(All, 2, shuffle: false)));

    [Fact]
    public void SpecialsSeasonKeepsEverySpecial() =>
        Assert.Equal(["0x1", "0x2"], Ids(PlayQueue.Season(All, 0, shuffle: false)));

    [Fact]
    public void ShuffleKeepsTheSameItemsInAnotherOrder()
    {
        var items = Enumerable.Range(1, 30).Select(i => Ep($"e{i}", 1, i)).ToList();

        var shuffled = PlayQueue.Of(items, shuffle: true, new Random(7));

        Assert.Equal(items.Select(i => i.Id).Order(), Ids(shuffled).Order());
        Assert.NotEqual(items.Select(i => i.Id), Ids(shuffled));
    }

    [Fact]
    public void AfterAndContains()
    {
        var queue = PlayQueue.Of([S1E2, S1E1], shuffle: false);

        Assert.Equal(S1E1, queue.After("1x2"));
        Assert.Null(queue.After("1x1"));
        Assert.Null(queue.After("nope"));
        Assert.True(queue.Contains("1x1"));
        Assert.False(queue.Contains("2x1"));
        Assert.Equal(S1E2, queue.First);
    }
}
