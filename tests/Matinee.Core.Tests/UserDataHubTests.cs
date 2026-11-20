using Matinee.Core.UserData;
using Matinee.Tests.Fakes;

namespace Matinee.Core.Tests;

public sealed class UserDataHubTests
{
    private readonly FakeMediaServer _server = new();
    private static readonly MediaItem Episode = new("ep-1", "E1", MediaItemKind.Episode, "s1", "Show", 1, 1, null, null, false);

    [Fact]
    public async Task ChangeIsAnnouncedBeforeTheServerReplies()
    {
        var gate = new TaskCompletionSource();
        _server.BeforeCall = (_, _) => gate.Task;
        var hub = new UserDataHub(_server);
        var seen = new List<UserDataChange>();
        hub.Changed += seen.Add;

        var call = hub.SetPlayedAsync(Episode, true);

        Assert.Equal([new UserDataChange("ep-1", true, null)], seen);
        gate.SetResult();
        await call;
        Assert.Single(seen);
        Assert.Contains("SetPlayedAsync(ep-1, True)", _server.Calls);
    }

    [Fact]
    public async Task FailureRevertsForEverySubscriber()
    {
        _server.Throws[nameof(FakeMediaServer.SetPlayedAsync)] = new HttpRequestException("down");
        var hub = new UserDataHub(_server);
        var first = new List<bool?>();
        var second = new List<bool?>();
        hub.Changed += c => first.Add(c.Played);
        hub.Changed += c => second.Add(c.Played);

        await Assert.ThrowsAsync<HttpRequestException>(() => hub.SetPlayedAsync(Episode, true));

        Assert.Equal([true, false], first);
        Assert.Equal([true, false], second);
    }

    [Fact]
    public async Task VersionCountsAppliedAndRevertedChanges()
    {
        var hub = new UserDataHub(_server);
        await hub.SetFavoriteAsync(Episode, true);
        Assert.Equal(1, hub.Version);

        _server.Throws[nameof(FakeMediaServer.SetFavoriteAsync)] = new HttpRequestException("down");
        await Assert.ThrowsAsync<HttpRequestException>(() => hub.SetFavoriteAsync(Episode, false));

        Assert.Equal(3, hub.Version);
    }

    [Fact]
    public async Task FavoriteOnlyTouchesFavorite()
    {
        var hub = new UserDataHub(_server);
        UserDataChange? seen = null;
        hub.Changed += c => seen = c;

        await hub.SetFavoriteAsync(Episode with { IsFavorite = false }, true);

        Assert.Equal(new UserDataChange("ep-1", null, true), seen);
    }

    [Fact]
    public async Task RevertRestoresThePreviousValue()
    {
        _server.Throws[nameof(FakeMediaServer.SetFavoriteAsync)] = new HttpRequestException("down");
        var hub = new UserDataHub(_server);
        var seen = new List<bool?>();
        hub.Changed += c => seen.Add(c.IsFavorite);

        await Assert.ThrowsAsync<HttpRequestException>(() => hub.SetFavoriteAsync(Episode with { IsFavorite = true }, false));

        Assert.Equal([false, true], seen);
    }
}
