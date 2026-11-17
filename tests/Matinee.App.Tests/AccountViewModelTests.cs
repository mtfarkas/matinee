using Avalonia.Headless.XUnit;
using Matinee.App.Features.Settings;
using Matinee.App.Features.Shell;
using Matinee.App.Navigation;
using Matinee.Core.Account;
using Matinee.Jellyfin.Tests;

namespace Matinee.App.Tests;

public sealed class AccountViewModelTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly InMemorySecretStore _secrets = new("tok-abc");
    private readonly StubHttpHandler _http = new();

    public void Dispose() => _dir.Dispose();

    private async Task<(AppServices Services, AccountViewModel Account)> SignedIn()
    {
        await new AccountStore(_dir.Path).SaveAsync(
            new SavedAccount(new Uri("http://pi.local:8096/"), "Pi", "user-1", "mate"), CancellationToken.None);
        var services = AppServices.Create(new AppEnvironment(_dir.Path, _secrets, _http, _http, TimeProvider.System));
        var shell = Assert.IsType<ShellViewModel>(services.Root.Current);
        return (services, Assert.IsType<AccountViewModel>(shell.SettingsItem.Create()));
    }

    [AvaloniaFact]
    public async Task ShowsServerAndUser()
    {
        var (_, account) = await SignedIn();

        Assert.Equal(("Pi", "mate", "http://pi.local:8096/"), (account.ServerName, account.UserName, account.ServerAddress));
    }

    [AvaloniaFact]
    public async Task SignOutRevokesClearsAndShowsLogin()
    {
        var (services, account) = await SignedIn();
        var deviceId = services.Accounts.DeviceId;
        _http.Enqueue(System.Net.HttpStatusCode.NoContent);

        await account.SignOutCommand.ExecuteAsync(null);

        var logout = Assert.Single(_http.Requests);
        Assert.Equal("/Sessions/Logout", logout.Path);
        Assert.Contains("Token=\"tok-abc\"", logout.Authorization);
        Assert.Null(_secrets.Token);
        Assert.Null(new AccountStore(_dir.Path).Load());
        Assert.Equal(deviceId, new AccountStore(_dir.Path).DeviceId);
        Assert.Equal(RootScreen.Login, services.Root.Screen);
        Assert.Null(services.Server);
    }

    [AvaloniaFact]
    public async Task SignOutStillSignsOutWhenServerUnreachable()
    {
        var (services, account) = await SignedIn();
        _http.EnqueueException(new HttpRequestException("No route to host"));

        await account.SignOutCommand.ExecuteAsync(null);

        Assert.Null(_secrets.Token);
        Assert.Equal(RootScreen.Login, services.Root.Screen);
    }
}
