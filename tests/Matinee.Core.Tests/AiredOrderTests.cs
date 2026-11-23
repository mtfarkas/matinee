using Matinee.Core.Episodes;

namespace Matinee.Core.Tests;

public class AiredOrderTests
{
    private static MediaItem E(string id, int? season, int? episode, SpecialPlacement? placement = null) =>
        new(id, id, MediaItemKind.Episode, "series", "Series", season, episode, null, null, false, Placement: placement);

    private static SpecialPlacement Before(int season, int? episode = null) => new(season, null, episode);
    private static SpecialPlacement After(int season) => new(null, season, null);

    [Fact]
    public void SpecialAiringBeforeAnEpisodeSitsJustBeforeIt()
    {
        var eps = new[] { E("s2e3", 2, 3), E("s2e1", 2, 1), E("sp", 0, 5, Before(2, 3)), E("s2e2", 2, 2) };

        Assert.Equal(["s2e1", "s2e2", "sp", "s2e3"], AiredOrder.Season(eps, 2).Select(e => e.Id));
    }

    [Fact]
    public void SpecialsBeforeTheSameEpisodeKeepTheirOwnOrder()
    {
        var eps = new[] { E("s2e3", 2, 3), E("sp9", 0, 9, Before(2, 3)), E("sp8", 0, 8, Before(2, 3)), E("s2e2", 2, 2) };

        Assert.Equal(["s2e2", "sp8", "sp9", "s2e3"], AiredOrder.Season(eps, 2).Select(e => e.Id));
    }

    [Fact]
    public void SpecialAiringBeforeASeasonWithoutEpisodeOpensIt()
    {
        var eps = new[] { E("s2e1", 2, 1), E("sp", 0, 1, Before(2)) };

        Assert.Equal(["sp", "s2e1"], AiredOrder.Season(eps, 2).Select(e => e.Id));
    }

    [Fact]
    public void SpecialAiringAfterASeasonClosesItEvenAfterUnnumbered()
    {
        var eps = new[] { E("sp", 0, 1, After(2)), E("n", 2, null), E("s2e1", 2, 1) };

        Assert.Equal(["s2e1", "n", "sp"], AiredOrder.Season(eps, 2).Select(e => e.Id));
    }

    [Fact]
    public void AfterWinsOverBeforeLikeJellyfin()
    {
        var eps = new[] { E("sp", 0, 1, new SpecialPlacement(3, 2, 1)), E("s2e1", 2, 1), E("s3e1", 3, 1) };

        Assert.Equal(["s2e1", "sp"], AiredOrder.Season(eps, 2).Select(e => e.Id));
        Assert.Equal(["s3e1"], AiredOrder.Season(eps, 3).Select(e => e.Id));
    }

    [Fact]
    public void SpecialsSeasonListsEverySpecialByNumberIgnoringPlacement()
    {
        var eps = new[] { E("sp2", 0, 2, Before(1)), E("sp1", 0, 1, After(3)), E("s1e1", 1, 1) };

        Assert.Equal(["sp1", "sp2"], AiredOrder.Season(eps, 0).Select(e => e.Id));
    }

    [Fact]
    public void UnplacedSpecialsStayOutOfNumberedSeasons()
    {
        var eps = new[] { E("sp", 0, 1), E("s1e1", 1, 1) };

        Assert.Equal(["s1e1"], AiredOrder.Season(eps, 1).Select(e => e.Id));
    }

    [Fact]
    public void PlacedSeasonOnlyForSpecials()
    {
        Assert.Equal(2, AiredOrder.PlacedSeason(E("sp", 0, 1, Before(2, 1))));
        Assert.Null(AiredOrder.PlacedSeason(E("sp", 0, 1)));
        Assert.Null(AiredOrder.PlacedSeason(E("odd", 1, 1, Before(2, 1))));
    }
}
