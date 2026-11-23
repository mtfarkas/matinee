using Matinee.Core;
using static Matinee.Jellyfin.Tests.JellyfinServerBrowsingTests;

namespace Matinee.Jellyfin.Tests;

public class JellyfinServerFilterTests
{
    private const string FiltersJson =
        """{"Genres":["Action","Drama"],"Tags":["x"],"OfficialRatings":["PG-13","R"],"Years":[1999,2004,2001]}""";

    [Fact]
    public async Task LibraryFilterOptionsComeFromItemsFilters()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(FiltersJson);

        var options = await server.GetFilterOptionsAsync("lib-movies", LibraryKind.Movies, CancellationToken.None);

        Assert.Equal(["Action", "Drama"], options.Genres);
        Assert.Equal(["PG-13", "R"], options.OfficialRatings);
        Assert.Equal([2004, 2001, 1999], options.Years); // newest first
        var request = Assert.Single(stub.Requests);
        Assert.Equal("/jellyfin/Items/Filters", request.Path);
        Assert.Equal("?userId=user-1&parentId=lib-movies&includeItemTypes=Movie,Series,Video", request.Query);
    }

    [Fact]
    public async Task CollectionFilterOptionsHaveNoTypeFilter()
    {
        var (server, stub) = Create();
        stub.EnqueueOk("{}");

        var options = await server.GetFilterOptionsAsync("box-1", null, CancellationToken.None);

        Assert.Empty(options.Genres);
        Assert.Empty(options.OfficialRatings);
        Assert.Empty(options.Years);
        Assert.Equal("?userId=user-1&parentId=box-1", stub.Requests[0].Query);
    }

    [Fact]
    public async Task EveryLibraryFilterOptionsCoverMoviesAndShows()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(FiltersJson);

        await server.GetFilterOptionsAsync(null, null, CancellationToken.None);

        Assert.Equal("?userId=user-1&includeItemTypes=Movie,Series", stub.Requests[0].Query);
    }

    [Fact]
    public async Task ItemsAcrossLibrariesAreMoviesAndShowsWithTheQuery()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("items-page.json"));

        var page = await server.GetItemsAsync(LibraryQuery.Default with { Genres = ["Drama"] }, 0, 50, CancellationToken.None);

        Assert.NotEmpty(page.Items);
        Assert.Equal("/jellyfin/Items", stub.Requests[0].Path);
        Assert.StartsWith("?userId=user-1&recursive=true&includeItemTypes=Movie,Series&sortBy=SortName&sortOrder=Ascending&genres=Drama",
            stub.Requests[0].Query);
        Assert.Contains("&startIndex=0&limit=50", stub.Requests[0].Query);
    }
}
