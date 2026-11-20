using Avalonia.Headless.XUnit;
using Matinee.App.Features.Settings;
using Matinee.App.Features.Shell;
using Matinee.App.Navigation;
using Matinee.Core.Account;
using Matinee.Jellyfin.Tests;

namespace Matinee.App.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly InMemorySecretStore _secrets = new("tok-abc");
    private readonly StubHttpHandler _http = new();

    public void Dispose() => _dir.Dispose();

    private async Task<(AppServices Services, SettingsViewModel Account)> SignedIn()
    {
        await new AccountStore(_dir.Path).SaveAsync(
            new SavedAccount(new Uri("http://pi.local:8096/"), "Pi", "user-1", "mate"), CancellationToken.None);
        var services = AppServices.Create(new AppEnvironment(_dir.Path, _secrets, _http, _http, TimeProvider.System));
        var shell = Assert.IsType<ShellViewModel>(services.Root.Current);
        return (services, Assert.IsType<SettingsViewModel>(shell.SettingsItem.Create()));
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
    public async Task LateAuthExpiryFromOldSessionDoesNotSignOutNewOne()
    {
        var (services, account) = await SignedIn();
        var oldShell = Assert.IsType<ShellViewModel>(services.Root.Current);
        oldShell.Selected = oldShell.Search; // a page with work tied to the old session
        var oldPage = oldShell.Pages.Current!;
        _http.Enqueue(System.Net.HttpStatusCode.NoContent); // logout

        await account.SignOutCommand.ExecuteAsync(null);
        Assert.True(oldPage.IsClosed); // the old shell's pages were closed

        var login = Assert.IsType<Features.Login.LoginViewModel>(services.Root.Current);
        _http.EnqueueOk("""{"ServerName":"Pi","Version":"10.10.3"}""").EnqueueOk("false")
            .EnqueueOk("""{"User":{"Id":"user-1","Name":"mate"},"AccessToken":"tok-new"}""");
        login.ServerAddress = "pi.local:8096";
        await login.ConnectCommand.ExecuteAsync(null);
        login.Username = "mate";
        await login.SignInCommand.ExecuteAsync(null);
        Assert.Equal(RootScreen.Shell, services.Root.Screen);

        // A slow request from the old shell finally comes back 401.
        await oldShell.Context.Guard.RunAsync(() => throw new Jellyfin.AuthExpiredException());

        Assert.Equal("tok-new", _secrets.Token);
        Assert.Equal(RootScreen.Shell, services.Root.Screen);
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

    [Fact]
    public async Task ReenteringSettingsWaitsForTheSaveInFlight()
    {
        // Closing Settings starts exactly such a save (its keywords); a page opened at once must show what it saved.
        using var f = new ShellFixture();
        using var gate = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var save = Task.Run(() => f.Settings.UpdateAsync(s =>
        {
            entered.TrySetResult();
            gate.Wait();
            return s with { IntroKeywords = ["prologue"] };
        }, CancellationToken.None));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var vm = new SettingsViewModel(f.Context);
        var opening = vm.OnNavigatedToAsync(CancellationToken.None);
        await Task.Delay(100);
        Assert.False(opening.IsCompleted);

        gate.Set();
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        await save;
        Assert.Equal("prologue", vm.IntroKeywordsText);
    }

    [Fact]
    public async Task RefreshOnSettingsKeepsTypedKeywords()
    {
        using var f = new ShellFixture();
        var shell = new ShellViewModel(f.Context);
        shell.Selected = shell.SettingsItem;
        var settings = Assert.IsType<SettingsViewModel>(shell.Pages.Current);
        await settings.CurrentLoad!;

        settings.IntroKeywordsText = "Intro, Opening"; // typed, cursor still in the box: never committed
        await shell.ReloadAllCommand.ExecuteAsync(null);
        await settings.CurrentLoad!;

        var expected = Matinee.Core.Segments.ChapterKeywords.Normalize(["Intro", "Opening"]);
        Assert.Equal(string.Join(", ", expected), settings.IntroKeywordsText);
        Assert.Equal(expected, f.Settings.Load().IntroKeywords);
    }
}
