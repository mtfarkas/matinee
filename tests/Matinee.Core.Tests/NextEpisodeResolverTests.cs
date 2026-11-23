using Matinee.Core.Episodes;

namespace Matinee.Core.Tests;

public class NextEpisodeResolverTests
{
    private static MediaItem E(string id, int? season, int? episode) =>
        new(id, id, MediaItemKind.Episode, "series", "Series", season, episode, null, null, false);

    [Fact]
    public void NextInSameSeason()
    {
        var eps = new[] { E("s1e1", 1, 1), E("s1e2", 1, 2), E("s1e3", 1, 3) };
        Assert.Equal("s1e3", NextEpisodeResolver.Next(eps, "s1e2")?.Id);
    }

    [Fact]
    public void CrossesIntoNextSeason()
    {
        var eps = new[] { E("s1e1", 1, 1), E("s1e2", 1, 2), E("s2e1", 2, 1) };
        Assert.Equal("s2e1", NextEpisodeResolver.Next(eps, "s1e2")?.Id);
    }

    [Fact]
    public void LastEpisodeReturnsNull()
    {
        var eps = new[] { E("s1e1", 1, 1), E("s1e2", 1, 2) };
        Assert.Null(NextEpisodeResolver.Next(eps, "s1e2"));
    }

    [Fact]
    public void UnorderedInputIsSorted()
    {
        var eps = new[] { E("s2e1", 2, 1), E("s1e2", 1, 2), E("s1e10", 1, 10), E("s1e1", 1, 1) };
        Assert.Equal("s1e2", NextEpisodeResolver.Next(eps, "s1e1")?.Id);
        Assert.Equal("s1e10", NextEpisodeResolver.Next(eps, "s1e2")?.Id);
        Assert.Equal("s2e1", NextEpisodeResolver.Next(eps, "s1e10")?.Id);
    }

    [Fact]
    public void SpecialsSkippedFromRegularSeason()
    {
        var eps = new[] { E("s0e1", 0, 1), E("s1e1", 1, 1), E("s1e2", 1, 2), E("s0e2", 0, 2) };
        Assert.Equal("s1e2", NextEpisodeResolver.Next(eps, "s1e1")?.Id);
        Assert.Null(NextEpisodeResolver.Next(eps, "s1e2"));
    }

    [Fact]
    public void SpecialsAreKeptWhenWatchingASpecial()
    {
        var eps = new[] { E("s1e1", 1, 1), E("s0e1", 0, 1), E("s0e2", 0, 2) };
        Assert.Equal("s0e2", NextEpisodeResolver.Next(eps, "s0e1")?.Id);
    }

    [Fact]
    public void PlacedSpecialPlaysInsideItsSeason()
    {
        var eps = new[]
        {
            E("s2e1", 2, 1), E("s2e2", 2, 2), E("s2e3", 2, 3),
            E("sp1", 0, 1) with { Placement = new SpecialPlacement(2, null, 3) },
            E("sp2", 0, 2) with { Placement = new SpecialPlacement(2, null, 3) },
            E("sp9", 0, 9),
        };

        Assert.Equal("sp1", NextEpisodeResolver.Next(eps, "s2e2")?.Id);
        Assert.Equal("sp2", NextEpisodeResolver.Next(eps, "sp1")?.Id);
        Assert.Equal("s2e3", NextEpisodeResolver.Next(eps, "sp2")?.Id);
        Assert.Null(NextEpisodeResolver.Next(eps, "s2e3"));
    }

    [Fact]
    public void SpecialAfterLastSeasonEndsTheShow()
    {
        var eps = new[] { E("s1e1", 1, 1), E("sp", 0, 1) with { Placement = new SpecialPlacement(null, 1, null) } };

        Assert.Equal("sp", NextEpisodeResolver.Next(eps, "s1e1")?.Id);
        Assert.Null(NextEpisodeResolver.Next(eps, "sp"));
    }

    [Fact]
    public void NullNumbersSortLast()
    {
        var eps = new[] { E("unknown", null, null), E("s1e1", 1, 1), E("s1e2", 1, 2) };
        Assert.Equal("unknown", NextEpisodeResolver.Next(eps, "s1e2")?.Id);
    }

    [Fact]
    public void UnknownCurrentIdReturnsNull()
    {
        var eps = new[] { E("s1e1", 1, 1), E("s1e2", 1, 2) };
        Assert.Null(NextEpisodeResolver.Next(eps, "nope"));
    }
}
