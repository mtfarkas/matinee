using Matinee.App.Navigation;
using Matinee.App.Playback;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Settings;
using Matinee.Core.Tracks;

namespace Matinee.App.Features.Shell;

/// <summary>What the signed-in pages share. Built by <see cref="AppServices"/>; tests build it over a fake server.</summary>
public sealed record ShellContext(
    IMediaServer Server,
    string ServerName,
    SessionGuard Guard,
    PlaybackPlanner Planner,
    IPlaybackLauncher Launcher,
    TrackMemoryStore TrackMemory,
    SettingsStore Settings,
    TimeProvider Time,
    Action<string> Notify,
    AccountInfo? Account = null,
    Func<Task>? SignOutAsync = null);

/// <summary>Who's signed in where, for the account page.</summary>
public sealed record AccountInfo(string ServerName, string UserName, string ServerAddress);

/// <summary>A page that talks to the server: 401s go through the session guard, and network failures read
/// "Can't reach {server}." above Retry.</summary>
public abstract class ServerPageViewModel(ShellContext context) : PageViewModel
{
    protected ShellContext Context { get; } = context;

    protected IMediaServer Server => Context.Server;

    public sealed override Task OnNavigatedToAsync(CancellationToken ct) => Context.Guard.RunAsync(() => LoadAsync(ct));

    protected abstract Task LoadAsync(CancellationToken ct);

    protected override string DescribeError(Exception error) => Unreachable(error)
        ? $"Can't reach {Context.ServerName}."
        : base.DescribeError(error);

    /// <summary>Connection failures and timeouts (HttpClient reports a timeout as a cancellation).</summary>
    public static bool Unreachable(Exception error) => error is HttpRequestException or TaskCanceledException or TimeoutException;
}
