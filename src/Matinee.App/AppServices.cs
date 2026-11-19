using System.Net;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Matinee.App.Features.Player;
using Matinee.App.Features.Login;
using Matinee.App.Features.Shell;
using Matinee.App.Images;
using Matinee.App.Navigation;
using Matinee.App.Platform.Windows;
using Matinee.App.Playback;
using Matinee.Core;
using Matinee.Core.Account;
using Matinee.Core.Playback;
using Matinee.Core.Settings;
using Matinee.Core.Tracks;
using Matinee.Jellyfin;
using Matinee.Mpv;

namespace Matinee.App;

/// <summary>What differs between the real app and tests: where data lives, the secret store, the HTTP stack, time.</summary>
public sealed record AppEnvironment(
    string DataDirectory,
    ISecretStore Secrets,
    HttpMessageHandler ApiHandler,
    HttpMessageHandler ImageHandler,
    TimeProvider Time)
{
    public static AppEnvironment ForCurrentUser()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Matinee v1 runs on Windows.");
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Matinee");
        return new AppEnvironment(data, new DpapiSecretStore(data), CreateHandler(), CreateHandler(), TimeProvider.System);
    }

    private static SocketsHttpHandler CreateHandler() => new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.All,
    };
}

/// <summary>
/// The composition root: every service is created here by hand (no container, no reflection) so cold start stays
/// cheap. Startup reads two small local files and never touches the network before the first frame.
/// </summary>
public sealed class AppServices
{
    private AppServices(AppEnvironment env)
    {
        Environment = env;
        Accounts = new AccountStore(env.DataDirectory);
        Settings = new SettingsStore(env.DataDirectory);
        TrackMemory = new TrackMemoryStore(env.DataDirectory);
        Secrets = env.Secrets;
        Api = new HttpClient(env.ApiHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15) };
        Images = new HttpClient(env.ImageHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
        Client = new JellyfinClientInfo(System.Environment.MachineName, Accounts.DeviceId, AppVersion);
        Root = new RootViewModel(CreateLogin, CreateShell, env.Time);
        Guard = new SessionGuard(Root, Secrets);
        Launcher = new PlayerLauncher(Root, CreatePlayer);
        ImageLoader = new ImageLoader(() => Server, new DiskImageCache(Path.Combine(env.DataDirectory, "images"), Images),
            new DisplayTrackedCache<string, Bitmap>(48L * 1024 * 1024, b => (long)b.PixelSize.Width * b.PixelSize.Height * 4));
        RemoteImage.Loader = ImageLoader;
    }

    public ImageLoader ImageLoader { get; }

    public AppEnvironment Environment { get; }
    public RootViewModel Root { get; }
    public AccountStore Accounts { get; }
    public SettingsStore Settings { get; }
    public TrackMemoryStore TrackMemory { get; }
    public ISecretStore Secrets { get; }
    public HttpClient Api { get; }
    public HttpClient Images { get; }
    public JellyfinClientInfo Client { get; }
    /// <summary>The current session's guard (a new one per session).</summary>
    public SessionGuard Guard { get; private set; }
    public IPlaybackLauncher Launcher { get; }
    public TimeProvider Time => Environment.Time;

    /// <summary>The signed-in server; null while signed out.</summary>
    public JellyfinServer? Server { get; private set; }

    public JellyfinSession? Session { get; private set; }

    public SavedAccount? Account { get; private set; }

    public static AppServices Create(AppEnvironment env)
    {
        var services = new AppServices(env);
        services.Start();
        Diagnostics.StartupTrace.Mark("services");
        return services;
    }

    private void Start()
    {
        var account = Accounts.Load();
        var token = Secrets.ReadToken();
        if (account is not null && token is not null)
        {
            UseSession(account, new JellyfinSession(account.ServerUri, account.UserId, token, account.UserName));
            Root.ShowShell();
        }
        else
        {
            Root.ShowLogin(null);
        }
    }

    private void UseSession(SavedAccount account, JellyfinSession session)
    {
        Account = account;
        Session = session;
        Server = new JellyfinServer(Api, session, Client);
        Guard.Retire();
        Guard = new SessionGuard(Root, Secrets);
    }

    private static string AppVersion =>
        typeof(AppServices).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    private ObservableObject CreateLogin(string? message)
    {
        var login = new LoginViewModel(new ServerProbe(Api, Client), new JellyfinAuthenticator(Api, Client), Time,
            message, Accounts.Load()?.ServerUri.ToString());
        login.SignedIn += OnSignedIn;
        return login;
    }

    /// <summary>Stores what's needed to skip login next time (token via the secret store), then opens the shell.</summary>
    private async void OnSignedIn(JellyfinSession session, PublicServerInfo server)
    {
        var account = new SavedAccount(server.ServerUri, server.ServerName, session.UserId, session.UserName ?? "");
        try
        {
            Secrets.WriteToken(session.AccessToken);
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or IOException or UnauthorizedAccessException)
        {
            // Signed in for this run; the next start asks to sign in again.
        }
        UseSession(account, session);
        Root.ShowShell();
        try
        {
            await Accounts.SaveAsync(account, CancellationToken.None);
        }
        catch (IOException)
        {
            // The session works for this run; next start just asks to sign in again.
        }
    }

    /// <summary>mpv target-colorspace-hint. auto passed the plan 3 HDR10 re-check (see the spike verdict).</summary>
    private const string ColorspaceHint = "auto";

    /// <summary>A player for one request: the session runs over the signed-in server, the series' track memory and the
    /// settings; the view supplies the video window mpv draws into.</summary>
    private PlayerViewModel CreatePlayer(PlayRequest request)
    {
        var server = Server ?? throw new InvalidOperationException("Playback needs a signed-in session.");
        var planner = new PlaybackPlanner(server, TrackMemory, () => Settings.Load().DefaultTracks);
        return new PlayerViewModel(request,
            player => new PlaybackSession(player, server, planner, TrackMemory, Settings.Load, Time),
            Settings, Time)
        {
            PlayerFactory = CreateMpvPlayer,
        };
    }

    private IPlayer CreateMpvPlayer(nint videoWindow)
    {
        var settings = Settings.Load();
        return MpvPlayer.Create(
            new ChildWindowSurface(videoWindow, ColorspaceHint),
            new PlayerOptions(settings.HardwareDecoding, settings.SubtitleScale, settings.CacheMiB,
                Log: line => System.Diagnostics.Debug.WriteLine(line)),
            action => Dispatcher.UIThread.Post(action));
    }

    private ObservableObject CreateShell()
    {
        var server = Server ?? throw new InvalidOperationException("The shell needs a signed-in session.");
        return new ShellViewModel(new ShellContext(
            server,
            Account?.ServerName ?? server.ToString()!,
            Guard,
            new PlaybackPlanner(server, TrackMemory, () => Settings.Load().DefaultTracks),
            Launcher,
            TrackMemory,
            Settings,
            Time,
            Root.ShowNotice,
            Account is { } account ? new AccountInfo(account.ServerName, account.UserName, account.ServerUri.ToString()) : null,
            SignOutAsync));
    }

    /// <summary>Last-resort handler for anything a command didn't catch: tell the user instead of crashing.</summary>
    public void HandleUnhandled(Exception error) => Root.ShowNotice("Something went wrong.");

    /// <summary>Revokes the token on the server (best effort, at most a few seconds), forgets the account and token,
    /// and returns to login. Works offline. The device id is kept.</summary>
    public async Task SignOutAsync()
    {
        if (Session is { } session)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try
            {
                await new JellyfinAuthenticator(Api, Client).LogoutAsync(session, timeout.Token);
            }
            catch (OperationCanceledException)
            {
                // The server didn't answer in time; the token is forgotten locally anyway.
            }
        }
        try
        {
            Secrets.DeleteToken();
            Accounts.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Signed out for this run regardless; a leftover file is tried again next sign-out.
        }
        Guard.Retire();
        Account = null;
        Session = null;
        Server = null;
        Root.ShowLogin(null);
    }
}

/// <summary>Temporary root content until the login and shell screens exist.</summary>
public sealed class PlaceholderScreenViewModel(string title, string? message) : ObservableObject
{
    public string Title { get; } = title;
    public string? Message { get; } = message;
}
