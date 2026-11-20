using System.Net;
using static Matinee.Jellyfin.Tests.JellyfinServerBrowsingTests;

namespace Matinee.Jellyfin.Tests;

public class JellyfinServerUserDataTests
{
    [Fact]
    public async Task MarkPlayedPosts()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.OK, "{}");

        await server.SetPlayedAsync("ep-1", true, CancellationToken.None);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Message.Method);
        Assert.Equal("/jellyfin/UserPlayedItems/ep-1", request.Path);
        Assert.Equal("?userId=user-1", request.Query);
    }

    [Fact]
    public async Task MarkUnplayedDeletes()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.OK, "{}");

        await server.SetPlayedAsync("ep-1", false, CancellationToken.None);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Delete, request.Message.Method);
        Assert.Equal("/jellyfin/UserPlayedItems/ep-1", request.Path);
        Assert.Equal("?userId=user-1", request.Query);
    }

    [Fact]
    public async Task FavoritePostsAndUnfavoriteDeletes()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.OK, "{}").Enqueue(HttpStatusCode.OK, "{}");

        await server.SetFavoriteAsync("m 1", true, CancellationToken.None);
        await server.SetFavoriteAsync("m 1", false, CancellationToken.None);

        Assert.Equal([HttpMethod.Post, HttpMethod.Delete], stub.Requests.Select(r => r.Message.Method));
        Assert.All(stub.Requests, r => Assert.Equal("/jellyfin/UserFavoriteItems/m%201", r.Path));
        Assert.All(stub.Requests, r => Assert.Equal("?userId=user-1", r.Query));
    }

    [Fact]
    public async Task UserDataCallsCarryToken()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.OK, "{}");

        await server.SetPlayedAsync("ep-1", true, CancellationToken.None);

        Assert.Equal(TokenHeader, stub.Requests[0].Authorization);
    }

    [Fact]
    public async Task UnauthorizedThrowsAuthExpired()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.Unauthorized);

        await Assert.ThrowsAsync<AuthExpiredException>(() => server.SetFavoriteAsync("m1", true, CancellationToken.None));
    }
}
