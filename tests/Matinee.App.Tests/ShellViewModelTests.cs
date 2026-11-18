using Matinee.App.Features.Home;
using Matinee.App.Features.Shell;
using Matinee.Core;

namespace Matinee.App.Tests;

public sealed class ShellViewModelTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    [Fact]
    public async Task RailBuiltFromLibrariesInOrderWithIcons()
    {
        _f.Server.Libraries =
        [
            new MediaLibrary("lib-shows", "Shows", LibraryKind.Shows),
            new MediaLibrary("lib-movies", "Movies", LibraryKind.Movies),
            new MediaLibrary("lib-home", "Home Videos", LibraryKind.Other),
        ];
        var shell = new ShellViewModel(_f.Context);

        await shell.StartAsync();

        Assert.Equal(["Home", "Shows", "Movies", "Home Videos", "Search"], shell.Rail.Select(r => r.Label));
        Assert.Equal(["IconHome", "IconShows", "IconMovies", "IconFolder", "IconSearch"], shell.Rail.Select(r => r.IconKey));
        Assert.Equal(("Settings", "IconSettings"), (shell.SettingsItem.Label, shell.SettingsItem.IconKey));
    }

    [Fact]
    public void NothingIsRequestedBeforeStart()
    {
        _ = new ShellViewModel(_f.Context);

        Assert.Empty(_f.Server.Calls);
    }

    [Fact]
    public async Task StartShowsHome()
    {
        var shell = new ShellViewModel(_f.Context);

        await shell.StartAsync();

        Assert.IsType<HomeViewModel>(shell.Pages.Current);
        Assert.Equal("Home", shell.Selected?.Label);
    }

    [Fact]
    public async Task SelectingRailResetsNavigator()
    {
        _f.Server.Libraries = [new MediaLibrary("lib-movies", "Movies", LibraryKind.Movies)];
        var shell = new ShellViewModel(_f.Context);
        await shell.StartAsync();
        shell.Open(ShellFixture.Item("movie-1"));
        Assert.True(shell.Pages.CanGoBack);

        shell.Selected = shell.Rail[1];

        Assert.False(shell.Pages.CanGoBack);
        Assert.NotNull(shell.Pages.Current);
        Assert.IsType<Matinee.App.Features.Library.LibraryViewModel>(shell.Pages.Current);
    }

    [Fact]
    public async Task BackGoesBackWithinTheShell()
    {
        var shell = new ShellViewModel(_f.Context);
        await shell.StartAsync();
        shell.Open(ShellFixture.Item("movie-1"));

        Assert.True(shell.TryGoBack());
        Assert.IsType<HomeViewModel>(shell.Pages.Current);
        Assert.False(shell.TryGoBack());
    }

    [Fact]
    public async Task ReselectingCurrentRailItemPopsToItsRoot()
    {
        var shell = new ShellViewModel(_f.Context);
        await shell.StartAsync();
        var home = shell.Pages.Current;
        shell.Open(ShellFixture.Item("movie-1"));

        shell.SelectCommand.Execute(shell.Home);

        Assert.Same(home, shell.Pages.Current); // same page, not reloaded
        Assert.False(shell.Pages.CanGoBack);
    }

    [Fact]
    public async Task SelectCommandSwitchesRailItem()
    {
        var shell = new ShellViewModel(_f.Context);
        await shell.StartAsync();

        shell.SelectCommand.Execute(shell.Search);

        Assert.Same(shell.Search, shell.Selected);
        Assert.True(shell.Search.IsSelected);
        Assert.False(shell.Home.IsSelected);
    }

    [Fact]
    public async Task HomeRetryAfterOutageFillsTheRail()
    {
        _f.Server.Throws["GetLibrariesAsync"] = new HttpRequestException("Pi asleep");
        _f.Server.Libraries = [new MediaLibrary("lib-movies", "Movies", LibraryKind.Movies)];
        var shell = new ShellViewModel(_f.Context);
        await shell.StartAsync();
        var home = Assert.IsType<HomeViewModel>(shell.Pages.Current);
        await home.CurrentLoad!;
        Assert.Equal(["Home", "Search"], shell.Rail.Select(r => r.Label));

        _f.Server.Throws.Clear();
        await home.RetryCommand.ExecuteAsync(null);

        Assert.Equal(["Home", "Movies", "Search"], shell.Rail.Select(r => r.Label));
        await home.RetryCommand.ExecuteAsync(null);
        Assert.Equal(3, shell.Rail.Count); // filled once
    }

    [Fact]
    public async Task LibraryLoadFailureKeepsHomeAndSearch()
    {
        _f.Server.Throws["GetLibrariesAsync"] = new HttpRequestException("down");
        var shell = new ShellViewModel(_f.Context);

        await shell.StartAsync();

        Assert.Equal(["Home", "Search"], shell.Rail.Select(r => r.Label));
    }
}
