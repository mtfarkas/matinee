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

    private static MediaItem Ep(string id, bool played = false) => new(id, id, MediaItemKind.Episode, "s1", "Show", 1, 1, null, null, played);

    [Fact]
    public async Task BatchAnnouncesEveryItemAtOnceThenCallsTheServerOneByOne()
    {
        var gate = new TaskCompletionSource();
        _server.BeforeCall = (_, _) => gate.Task;
        var hub = new UserDataHub(_server);
        var seen = new List<UserDataChange>();
        hub.Changed += seen.Add;

        var call = hub.SetPlayedAsync([Ep("a"), Ep("b"), Ep("c")], true);

        Assert.Equal(["a", "b", "c"], seen.Select(c => c.ItemId));
        Assert.All(seen, c => Assert.True(c.Played));
        Assert.Single(_server.Calls); // the second waits for the first
        gate.SetResult();
        await call;
        Assert.Equal(["SetPlayedAsync(a, True)", "SetPlayedAsync(b, True)", "SetPlayedAsync(c, True)"], _server.Calls);
    }

    [Fact]
    public async Task BatchFailurePutsBackOnlyWhatWasntDone()
    {
        var calls = 0;
        _server.BeforeCall = (_, _) => ++calls == 2 ? Task.FromException(new HttpRequestException("down")) : Task.CompletedTask;
        var hub = new UserDataHub(_server);
        var seen = new List<UserDataChange>();
        hub.Changed += seen.Add;

        await Assert.ThrowsAsync<HttpRequestException>(() => hub.SetPlayedAsync([Ep("a"), Ep("b"), Ep("c", played: true)], true));

        Assert.Equal(
            [
                new UserDataChange("a", true, null), new UserDataChange("b", true, null), new UserDataChange("c", true, null),
                new UserDataChange("b", false, null), new UserDataChange("c", true, null),
            ],
            seen);
        Assert.Equal(5, hub.Version);
    }

    [Fact]
    public async Task EmptyBatchDoesNothing()
    {
        var hub = new UserDataHub(_server);

        await hub.SetPlayedAsync([], true);

        Assert.Equal(0, hub.Version);
        Assert.Empty(_server.Calls);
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
