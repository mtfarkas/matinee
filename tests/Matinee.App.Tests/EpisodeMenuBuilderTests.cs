using Matinee.App.Features.Player;
using Matinee.Core;

namespace Matinee.App.Tests;

public sealed class EpisodeMenuBuilderTests
{
    private static MediaItem Ep(string id, int? season, int? episode) =>
        new(id, $"Episode {episode}", MediaItemKind.Episode, "series-1", "Show", season, episode, TimeSpan.FromMinutes(24), null, false);

    [Fact]
    public void GroupsOrderedWithSpecialsAndOther()
    {
        var menu = EpisodeMenuBuilder.Build([Ep("a", 2, 1), Ep("b", 0, 1), Ep("c", 1, 1), Ep("d", null, null)], "a");

        Assert.Equal(["Specials", "Season 1", "Season 2", "Other"], menu.Select(g => g.Title));
    }

    [Fact]
    public void OnlyCurrentSeasonExpanded()
    {
        var menu = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("b", 2, 1)], "b");

        Assert.Equal([false, true], menu.Select(g => g.IsExpanded));
    }

    [Fact]
    public void CurrentSpecialExpandsSpecials()
    {
        var menu = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("s", 0, 1), Ep("b", 2, 1)], "s");

        Assert.Equal(["Specials"], menu.Where(g => g.IsExpanded).Select(g => g.Title));
    }

    [Fact]
    public void PlacedSpecialIsListedInItsSeasonAndInSpecials()
    {
        var special = Ep("sp", 0, 4) with { Placement = new SpecialPlacement(2, null, 2) };
        var menu = EpisodeMenuBuilder.Build([Ep("a", 2, 1), Ep("b", 2, 2), special], "a");

        Assert.Equal(["sp"], menu[0].Episodes.Select(e => e.Episode.Id));
        Assert.Equal("S0 E4", menu[0].Episodes[0].Code);
        Assert.Equal(["a", "sp", "b"], menu[1].Episodes.Select(e => e.Episode.Id));
        Assert.Equal("Special", menu[1].Episodes[1].Code);
    }

    [Fact]
    public void CurrentPlacedSpecialExpandsOnlyItsSeason()
    {
        var special = Ep("sp", 0, 4) with { Placement = new SpecialPlacement(2, null, 2) };
        var menu = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("b", 2, 2), special], "sp");

        Assert.Equal(["Season 2"], menu.Where(g => g.IsExpanded).Select(g => g.Title));
    }

    [Fact]
    public void EntryCarriesCodeNameOverviewImageAndState()
    {
        var landscape = new ImageRef("e", ImageKind.Thumb, "t");
        var episode = Ep("e", 2, 5) with
        {
            Name = "The Trial", Overview = "Josef K. is arrested.", Landscape = landscape, Played = true,
            ResumePosition = TimeSpan.FromMinutes(12),
        };

        var entries = EpisodeMenuBuilder.Build([episode, Ep("f", 2, 6)], "f")[0].Episodes;

        var e = entries[0];
        Assert.Equal("S2 E5", e.Code);
        Assert.True(e.HasCode);
        Assert.Equal("The Trial", e.Name);
        Assert.Equal("Josef K. is arrested.", e.Overview);
        Assert.True(e.HasOverview);
        Assert.Same(landscape, e.Image);
        Assert.True(e.Played);
        Assert.Equal(0.5, e.Progress);
        Assert.True(e.HasProgress);
        Assert.Equal([false, true], entries.Select(x => x.IsCurrent));
    }

    [Fact]
    public void EntryWithoutNumbersOrOverview()
    {
        var backdrop = new ImageRef("e", ImageKind.Backdrop, "t");
        var episode = Ep("e", null, null) with { Overview = "  ", Backdrop = backdrop };

        var e = EpisodeMenuBuilder.Build([episode], "x")[0].Episodes[0];

        Assert.Null(e.Code);
        Assert.False(e.HasCode);
        Assert.False(e.HasOverview);
        Assert.Same(backdrop, e.Image);
        Assert.False(e.HasProgress);
    }

    [Fact]
    public void EpisodesOrderedByNumberUnnumberedLast()
    {
        var menu = EpisodeMenuBuilder.Build([Ep("n", 1, null), Ep("b", 1, 2), Ep("a", 1, 1)], "a");

        Assert.Equal(["a", "b", "n"], menu[0].Episodes.Select(e => e.Episode.Id));
    }

    [Fact]
    public void CollapsedSeasonBuildsNoRows()
    {
        // The view binds Rows, so a collapsed season creates no rows and loads no thumbnails.
        var menu = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("b", 2, 1)], "b");

        Assert.Empty(menu[0].Rows);
        Assert.Equal(["b"], menu[1].Rows.Select(e => e.Episode.Id));
    }

    [Fact]
    public void ExpandingFillsRowsAndNotifies()
    {
        var season = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("b", 2, 1)], "b")[0];
        var changed = new List<string?>();
        season.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        season.IsExpanded = true;

        Assert.Equal(["a"], season.Rows.Select(e => e.Episode.Id));
        Assert.Contains(nameof(SeasonGroup.Rows), changed);
    }

    [Fact]
    public void CurrentRowShowsNoProgress()
    {
        // Its resume point is from when it started; the seek bar shows where it really is.
        var current = Ep("e", 1, 1) with { ResumePosition = TimeSpan.FromMinutes(12) };

        var e = EpisodeMenuBuilder.Build([current], "e")[0].Episodes[0];

        Assert.False(e.HasProgress);
    }

    [Fact]
    public void EpisodeNumberWithoutSeasonShowsJustTheNumber()
    {
        var e = EpisodeMenuBuilder.Build([Ep("e", null, 5)], "x")[0].Episodes[0];

        Assert.Equal("E5", e.Code);
        Assert.True(e.HasCode);
    }

    [Fact]
    public void RebuildKeepsWhatTheUserOpenedOrClosed()
    {
        var first = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("b", 2, 1)], "b");
        first[0].IsExpanded = true;
        first[1].IsExpanded = false;

        var refreshed = EpisodeMenuBuilder.Build([Ep("a", 1, 1), Ep("b", 2, 1), Ep("c", 3, 1)], "b", keepExpansionFrom: first);

        Assert.Equal([true, false, false], refreshed.Select(g => g.IsExpanded)); // a new season starts by the usual rule
    }
}
