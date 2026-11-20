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
        Assert.EndsWith("&filters=IsUnplayed,IsFavorite",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { UnwatchedOnly = true, FavoritesOnly = true }));
        Assert.EndsWith("&filters=IsUnplayed",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { UnwatchedOnly = true }));
        Assert.EndsWith("&filters=IsFavorite",
            LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default with { FavoritesOnly = true }));
        Assert.DoesNotContain("filters", LibraryQueryParams.Build(LibraryKind.Movies, LibraryQuery.Default));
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
