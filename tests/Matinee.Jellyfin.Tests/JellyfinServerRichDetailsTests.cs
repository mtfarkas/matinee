using Matinee.Core;
using static Matinee.Jellyfin.Tests.JellyfinServerBrowsingTests;

namespace Matinee.Jellyfin.Tests;

/// <summary>Issue #34: people, ratings, tagline, studios and trailers on the details call, and the extra calls the
/// page makes (similar titles, local trailers, a person's titles).</summary>
public class JellyfinServerRichDetailsTests
{
    private const string ImageParams = "&enableImageTypes=Primary,Backdrop,Thumb&imageTypeLimit=1";

    private static async Task<(MediaItemDetails, StubHttpHandler)> Rich()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("details-movie-rich.json"));
        return (await server.GetItemDetailsAsync("movie-1", CancellationToken.None), stub);
    }

    [Fact]
    public async Task DetailsCallAsksForPeopleAndExtras()
    {
        var (_, stub) = await Rich();

        Assert.Equal("/jellyfin/Items/movie-1", stub.Requests[0].Path);
        Assert.Equal("?userId=user-1&fields=MediaSources,MediaStreams,Chapters,Overview,Genres,Trickplay," +
            "People,Studios,Taglines,RemoteTrailers,LocalTrailerCount", stub.Requests[0].Query);
    }

    [Fact]
    public async Task PlaybackSourcesCallDoesNotAskForPeople()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("details-movie-rich.json"));

        await server.GetPlaybackSourcesAsync("movie-1", CancellationToken.None);

        Assert.Equal("?userId=user-1&fields=MediaSources,MediaStreams,Chapters,Overview,Genres,Trickplay", stub.Requests[0].Query);
    }

    [Fact]
    public async Task CastComesFirstThenCrewWithJobsJoined()
    {
        var (details, _) = await Rich();

        Assert.Equal(
            [
                new Person("p-emily", "Emily Blunt", PersonKind.Actor, "Evelyn Abbott", new ImageRef("p-emily", ImageKind.Primary, "pe")),
                new Person("p-john", "John Krasinski", PersonKind.Actor, "Lee Abbott", new ImageRef("p-john", ImageKind.Primary, "pj")),
                new Person("p-noah", "Noah Jupe", PersonKind.Actor, null, null),
                new Person("p-cade", "Cade Woodward", PersonKind.GuestStar, "Beau Abbott", null),
                new Person("p-john", "John Krasinski", PersonKind.Director, "Director, Writer", new ImageRef("p-john", ImageKind.Primary, "pj")),
                new Person("p-woods", "Bryan Woods", PersonKind.Writer, "Writer", null),
            ],
            details.People);
    }

    [Fact]
    public async Task RatingsTaglineAndStudiosAreMapped()
    {
        var (details, _) = await Rich();

        Assert.Equal(7.354, details.CommunityRating!.Value, 3);
        Assert.Equal(96, details.CriticRating);
        Assert.Equal("Silence is survival.", details.Tagline);
        Assert.Equal(["Platinum Dunes", "Paramount"], details.Studios);
    }

    [Fact]
    public async Task TrailersKeepTheCountAndOnlyWebLinks()
    {
        var (details, _) = await Rich();

        Assert.Equal(1, details.LocalTrailerCount);
        Assert.Equal([new Uri("https://www.youtube.com/watch?v=WR7cc5t7tv8"), new Uri("http://example.org/trailer")],
            details.RemoteTrailers);
    }

    [Fact]
    public async Task DetailsWithoutExtrasHaveEmptyLists()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("details-movie.json"));

        var details = await server.GetItemDetailsAsync("movie-1", CancellationToken.None);

        Assert.Equal((null, null, null, 0), (details.Tagline, details.CommunityRating, details.CriticRating, details.LocalTrailerCount));
        Assert.Empty(details.People);
        Assert.Empty(details.Studios);
        Assert.Empty(details.RemoteTrailers);
    }

    [Fact]
    public async Task SimilarAsksForALimitedListWithUserData()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("items-page.json"));

        var items = await server.GetSimilarAsync("movie-1", 12, CancellationToken.None);

        Assert.Equal(4, items.Count);
        Assert.Equal("/jellyfin/Items/movie-1/Similar", stub.Requests[0].Path);
        Assert.Equal("?userId=user-1&limit=12&fields=UserData" + ImageParams, stub.Requests[0].Query);
    }

    [Fact]
    public async Task LocalTrailersAreAPlainList()
    {
        var (server, stub) = Create();
        stub.EnqueueOk("""[{ "Id": "tr-1", "Name": "Trailer", "Type": "Trailer", "RunTimeTicks": 1500000000 }]""");

        var trailers = await server.GetLocalTrailersAsync("movie-1", CancellationToken.None);

        var trailer = Assert.Single(trailers);
        Assert.Equal(("tr-1", "Trailer", TimeSpan.FromMinutes(2.5)), (trailer.Id, trailer.Name, trailer.Runtime));
        Assert.Equal("/jellyfin/Items/movie-1/LocalTrailers", stub.Requests[0].Path);
        Assert.Equal("?userId=user-1", stub.Requests[0].Query);
    }

    [Fact]
    public async Task PersonItemsArePagedMoviesAndShowsWithThePerson()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("items-page.json"));

        var page = await server.GetPersonItemsAsync("p&1", LibraryQuery.Default, 40, 20, CancellationToken.None);

        Assert.Equal(4, page.Items.Count);
        Assert.Equal("/jellyfin/Items", stub.Requests[0].Path);
        var query = stub.Requests[0].Query;
        Assert.StartsWith("?userId=user-1&personIds=p%261&recursive=true&includeItemTypes=Movie,Series&", query);
        Assert.EndsWith("&fields=UserData&startIndex=40&limit=20" + ImageParams, query);
        Assert.Contains("sortBy=", query, StringComparison.OrdinalIgnoreCase);
    }
}
