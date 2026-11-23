namespace Matinee.Core.Tests;

public class LibraryQueryModelTests
{
    [Fact]
    public void DefaultHasNoFilters()
    {
        Assert.False(LibraryQuery.Default.HasFilters);
        Assert.Equal(0, LibraryQuery.Default.FilterCount);
        Assert.Empty(LibraryQuery.Default.Genres);
        Assert.Empty(LibraryQuery.Default.OfficialRatings);
        Assert.Null(LibraryQuery.Default.Years);
    }

    [Fact]
    public void ListsCompareByValue()
    {
        var a = LibraryQuery.Default with { Genres = ["Drama", "Comedy"], OfficialRatings = ["PG"], Years = YearRange.Decade(1990) };
        var b = LibraryQuery.Default with { Genres = new List<string> { "Drama", "Comedy" }, OfficialRatings = ["PG"], Years = new YearRange(1990, 1999) };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, b with { Genres = ["Drama"] });
        Assert.NotEqual(a, b with { NameLessThan = "c" });
    }

    [Fact]
    public void FilterCountCountsEachChosenValue()
    {
        var query = LibraryQuery.Default with
        {
            UnwatchedOnly = true, Genres = ["Drama", "Comedy"], OfficialRatings = ["R"], Years = YearRange.Single(2004),
        };

        Assert.True(query.HasFilters);
        Assert.Equal(4, query.FilterCount); // genres, rating, year; the toolbar toggles aren't in the flyout count
    }

    [Fact]
    public void ClearFiltersKeepsSortAndToggles()
    {
        var query = new LibraryQuery(LibrarySort.Rating, true, true, false) { Genres = ["Drama"], Years = YearRange.Decade(2010) };

        Assert.Equal(new LibraryQuery(LibrarySort.Rating, true, true, false), query.WithoutFilters());
    }

    [Fact]
    public void YearRanges()
    {
        Assert.Equal(new YearRange(1990, 1999), YearRange.Decade(1994));
        Assert.Equal(new[] { 1990, 1991, 1992, 1993, 1994, 1995, 1996, 1997, 1998, 1999 }, YearRange.Decade(1990).Years);
        Assert.Equal(new[] { 2004 }, YearRange.Single(2004).Years);
        Assert.True(YearRange.Decade(1990).IsDecade);
        Assert.False(YearRange.Single(1990).IsDecade);
        Assert.Equal("1990s", YearRange.Decade(1990).Label);
        Assert.Equal("2004", YearRange.Single(2004).Label);
    }
}
