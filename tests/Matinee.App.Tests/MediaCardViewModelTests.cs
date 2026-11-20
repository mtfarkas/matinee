using Matinee.App.Features.Cards;
using Matinee.App.Features.Home;
using Matinee.App.Features.Shell;
using Matinee.Core;
using Matinee.Core.UserData;

namespace Matinee.App.Tests;

public sealed class MediaCardViewModelTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    private sealed class RecordingActions : ICardActions
    {
        public List<(string Id, bool Played, bool Value)> PlayedCalls { get; } = [];
        public List<(string Id, bool IsFavorite, bool Value)> FavoriteCalls { get; } = [];
        public void Open(MediaItem item) { }
        public Task PlayAsync(MediaItem item) => Task.CompletedTask;

        public Task SetPlayedAsync(MediaItem item, bool played)
        {
            PlayedCalls.Add((item.Id, item.Played, played));
            return Task.CompletedTask;
        }

        public Task SetFavoriteAsync(MediaItem item, bool favorite)
        {
            FavoriteCalls.Add((item.Id, item.IsFavorite, favorite));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void ApplyUpdatesOnlyMatchingItem()
    {
        var card = new MediaCardViewModel(ShellFixture.Item("m1"), CardShape.Poster, new RecordingActions());

        card.Apply(new UserDataChange("m2", true, true));
        Assert.False(card.Played);
        Assert.False(card.IsFavorite);

        card.Apply(new UserDataChange("m1", true, null));
        Assert.True(card.Played);
        Assert.False(card.IsFavorite);
        Assert.Equal("Mark as unwatched", card.WatchedLabel);

        card.Apply(new UserDataChange("m1", null, true));
        Assert.True(card.Played);
        Assert.True(card.IsFavorite);
        Assert.Equal("Remove from favorites", card.FavoriteLabel);
    }

    [Fact]
    public void CollectionCardCannotBeMarkedWatched()
    {
        Assert.False(new MediaCardViewModel(ShellFixture.Item("c1", MediaItemKind.Collection), CardShape.Poster, new RecordingActions())
            .CanMarkWatched);
        Assert.True(new MediaCardViewModel(ShellFixture.Item("m1"), CardShape.Poster, new RecordingActions()).CanMarkWatched);
    }

    [Fact]
    public async Task ToggleWatchedCallsActionsWithOppositeState()
    {
        var actions = new RecordingActions();
        var card = new MediaCardViewModel(ShellFixture.Item("m1"), CardShape.Poster, actions);
        card.Apply(new UserDataChange("m1", true, true)); // the card now shows watched + favorite

        await card.ToggleWatchedCommand.ExecuteAsync(null);
        await card.ToggleFavoriteCommand.ExecuteAsync(null);

        Assert.Equal([("m1", true, false)], actions.PlayedCalls);     // passes the state shown now, asks for the opposite
        Assert.Equal([("m1", true, false)], actions.FavoriteCalls);
    }

    [Fact]
    public async Task HomeCardsFollowAChangeMadeElsewhere()
    {
        _f.Server.NextUp = [ShellFixture.Item("ep-1", MediaItemKind.Episode, seriesId: "s1")];
        var shell = new ShellViewModel(_f.Context);
        var home = new HomeViewModel(_f.Context, shell);
        await home.OnNavigatedToAsync(CancellationToken.None);

        await _f.Context.UserData.SetPlayedAsync(ShellFixture.Item("ep-1", MediaItemKind.Episode), true);

        Assert.True(home.NextUp.Single().Played);
    }

    [Fact]
    public async Task ClosedPageStopsListening()
    {
        _f.Server.NextUp = [ShellFixture.Item("ep-1", MediaItemKind.Episode, seriesId: "s1")];
        var shell = new ShellViewModel(_f.Context);
        var home = new HomeViewModel(_f.Context, shell);
        shell.Pages.Push(home);
        await home.CurrentLoad!;
        var card = home.NextUp.Single();

        shell.Pages.Clear();
        await _f.Context.UserData.SetPlayedAsync(ShellFixture.Item("ep-1", MediaItemKind.Episode), true);

        Assert.False(card.Played);
    }

    [Fact]
    public async Task FailedToggleShowsOneNoticeAndReverts()
    {
        _f.Server.NextUp = [ShellFixture.Item("ep-1", MediaItemKind.Episode, seriesId: "s1")];
        _f.Server.Throws[nameof(_f.Server.SetPlayedAsync)] = new HttpRequestException("down");
        var shell = new ShellViewModel(_f.Context);
        var home = new HomeViewModel(_f.Context, shell);
        await home.OnNavigatedToAsync(CancellationToken.None);
        var card = home.NextUp.Single();

        await card.ToggleWatchedCommand.ExecuteAsync(null);

        Assert.False(card.Played);
        Assert.Equal(["Can't reach Pi."], _f.Notices);
    }

    [Fact]
    public async Task ServerErrorNoticeNamesTheItem()
    {
        _f.Server.Throws[nameof(_f.Server.SetFavoriteAsync)] = new InvalidDataException("odd reply");
        var shell = new ShellViewModel(_f.Context);

        await shell.SetFavoriteAsync(ShellFixture.Item("Dune"), true);

        Assert.Equal(["Couldn't update Dune."], _f.Notices);
    }
}
