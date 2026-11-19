using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.App.Features.Shell;
using Matinee.App.Navigation;

namespace Matinee.App.Tests;

public sealed class RootViewModelTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    private sealed class Login : ObservableObject;

    [Fact]
    public async Task CanGoBackFollowsTheShellsPageStack()
    {
        ShellViewModel? shell = null;
        var root = new RootViewModel(_ => new Login(), () => shell = new ShellViewModel(_f.Context), TimeProvider.System);
        root.ShowShell();
        await shell!.StartAsync();
        Assert.False(root.CanGoBack);

        shell.Open(ShellFixture.Item("movie-1"));
        Assert.True(root.CanGoBack);
        Assert.True(root.GoBackCommand.CanExecute(null));

        root.GoBackCommand.Execute(null);
        Assert.False(root.CanGoBack);
        Assert.IsType<Features.Home.HomeViewModel>(shell.Pages.Current);
    }

    [Fact]
    public async Task LoginScreenHasNoBack()
    {
        ShellViewModel? shell = null;
        var root = new RootViewModel(_ => new Login(), () => shell = new ShellViewModel(_f.Context), TimeProvider.System);
        root.ShowShell();
        await shell!.StartAsync();
        shell.Open(ShellFixture.Item("movie-1"));

        root.ShowLogin(null);

        Assert.False(root.CanGoBack);
        shell.Open(ShellFixture.Item("movie-2")); // the old shell no longer drives the root
        Assert.False(root.CanGoBack);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task ShowLoginFromABackgroundThreadBuildsOnTheUiThread()
    {
        // The token expiring while a request runs on a background continuation (SessionGuard).
        bool? builtOnUi = null;
        var root = new RootViewModel(_ =>
        {
            builtOnUi = Avalonia.Threading.Dispatcher.UIThread.CheckAccess();
            return new Login();
        }, () => new Login(), TimeProvider.System);

        await Task.Run(() => root.ShowLogin("x"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(builtOnUi);
        Assert.Equal(RootScreen.Login, root.Screen);
    }
}
