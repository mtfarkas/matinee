using Matinee.App.Navigation;
using Matinee.Core.Playback;

namespace Matinee.App.Playback;

/// <summary>Starts playback of a fully resolved request. Plan 3 supplies the mpv implementation.</summary>
public interface IPlaybackLauncher
{
    Task LaunchAsync(PlayRequest request, CancellationToken ct);
}

/// <summary>Stand-in until the player lands: tells the user rather than silently doing nothing.</summary>
public sealed class PendingPlaybackLauncher(RootViewModel root) : IPlaybackLauncher
{
    public const string Message = "Playback arrives in the next update.";

    public Task LaunchAsync(PlayRequest request, CancellationToken ct)
    {
        root.ShowNotice(Message);
        return Task.CompletedTask;
    }
}
