using Matinee.Core;
using Matinee.Jellyfin.Mapping;

namespace Matinee.Jellyfin.Tests;

public class LibraryQueryTests
{
    [Fact]
    public void DefaultIsNameAscending() =>
        Assert.Equal("&sortBy=SortName&sortOrder=Ascending", LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default));

    [Fact]
    public void DateAddedInShowsUsesLastContentAdded()
    {
        var query = LibraryQuery.Default with { Sort = LibrarySort.DateAdded, Descending = true };

        Assert.Equal("&sortBy=DateLastContentAdded,SortName&sortOrder=Descending", LibraryQueryParams.Build(LibraryKind.Shows, query));
        Assert.Equal("&sortBy=DateCreated,SortName&sortOrder=Descending", LibraryQueryParams.Build(LibraryKind.Movies, query));
        Assert.Equal("&sortBy=DateCreated,SortName&sortOrder=Descending", LibraryQueryParams.Build(null, query));
    }

    [Theory]
    [InlineData(LibrarySort.ReleaseDate, "PremiereDate,SortName")]
    [InlineData(LibrarySort.Rating, "CommunityRating,SortName")]
    [InlineData(LibrarySort.Runtime, "Runtime,SortName")]
    public void OtherSortsMap(LibrarySort sort, string sortBy) =>
        Assert.Equal($"&sortBy={sortBy}&sortOrder=Ascending",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { Sort = sort }));

    [Fact]
    public void FiltersCombine()
    {
        Assert.Contains("&filters=IsUnplayed,IsFavorite",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { UnwatchedOnly = true, FavoritesOnly = true }));
        Assert.Contains("&filters=IsUnplayed",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { UnwatchedOnly = true }));
        Assert.Contains("&filters=IsFavorite",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { FavoritesOnly = true }));
        Assert.DoesNotContain("filters", LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default));
    }

    [Fact]
    public void GenresAndRatingsArePipeJoinedAndEscaped()
    {
        var query = LibraryQuery.Default with { Genres = ["Sci-Fi & Fantasy", "Drama"], OfficialRatings = ["PG-13", "TV-MA"] };

        var result = LibraryQueryParams.Build(LibraryKind.Movies, query);

        Assert.Contains("&genres=Sci-Fi%20%26%20Fantasy%7CDrama", result);
        Assert.Contains("&officialRatings=PG-13%7CTV-MA", result);
    }

    [Fact]
    public void YearsListEveryYearInTheRange()
    {
        Assert.Contains("&years=1990,1991,1992,1993,1994,1995,1996,1997,1998,1999",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { Years = YearRange.Decade(1990) }));
        Assert.Contains("&years=2004", LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { Years = YearRange.Single(2004) }));
    }

    [Fact]
    public void NameLessThanIsPassed() =>
        Assert.Contains("&nameLessThan=m",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { NameLessThan = "m" }));

    [Fact]
    public void NoFilterParamsByDefault()
    {
        var result = LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default);

        Assert.DoesNotContain("genres", result);
        Assert.DoesNotContain("officialRatings", result);
        Assert.DoesNotContain("years", result);
        Assert.DoesNotContain("nameLessThan", result);
    }

    [Theory]
    [InlineData(LibrarySort.Name, false)]
    [InlineData(LibrarySort.DateAdded, true)]
    [InlineData(LibrarySort.ReleaseDate, true)]
    [InlineData(LibrarySort.Rating, true)]
    [InlineData(LibrarySort.Runtime, true)]
    public void DefaultDirectionPerSort(LibrarySort sort, bool descending) =>
        Assert.Equal(descending, LibraryQuery.DefaultDescending(sort));
}
