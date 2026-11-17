using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Matinee.App.Navigation;
using Matinee.Core.Account;
using Matinee.Jellyfin.Tests;

namespace Matinee.App.Tests;

public sealed class StartupTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private AppServices Create(ISecretStore secrets, StubHttpHandler http) =>
        AppServices.Create(new AppEnvironment(_dir.Path, secrets, http, http, TimeProvider.System));

    [AvaloniaFact]
    public void StartupWithoutAccountShowsLogin()
    {
        var services = Create(new InMemorySecretStore(), new StubHttpHandler());

        var window = new MainWindow { DataContext = services.Root };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(RootScreen.Login, services.Root.Screen);
        Assert.NotNull(window.Content);
    }

    [AvaloniaFact]
    public void TokenWithoutAccountShowsLogin()
    {
        var services = Create(new InMemorySecretStore("tok-abc"), new StubHttpHandler());

        Assert.Equal(RootScreen.Login, services.Root.Screen);
    }

    [AvaloniaFact]
    public async Task StartupWithSavedSessionDoesNotTouchNetwork()
    {
        await new AccountStore(_dir.Path).SaveAsync(
            new SavedAccount(new Uri("http://pi.local:8096/"), "Pi", "user-1", "mate"), CancellationToken.None);
        var http = new StubHttpHandler(); // no queued responses: any request before the first frame would be recorded

        var services = Create(new InMemorySecretStore("tok-abc"), http);
        var window = new MainWindow { DataContext = services.Root };
        window.Show();

        Assert.Equal(RootScreen.Shell, services.Root.Screen);
        Assert.Empty(http.Requests);
        Assert.NotNull(services.Server);
    }
}
