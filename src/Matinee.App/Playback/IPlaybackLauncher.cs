using Matinee.App.Features.Player;
using Matinee.App.Navigation;
using Matinee.Core.Playback;

namespace Matinee.App.Playback;

/// <summary>Starts playback of a fully resolved request.</summary>
public interface IPlaybackLauncher
{
    Task LaunchAsync(PlayRequest request, CancellationToken ct);
}

/// <summary>Opens the player layer above the shell and returns; playback runs until the player closes. A second
/// launch while a player is open is ignored (the shell is hidden, so it can only come from a stray click).</summary>
public sealed class PlayerLauncher(RootViewModel root, Func<PlayRequest, PlayerViewModel> create) : IPlaybackLauncher
{
    public Task LaunchAsync(PlayRequest request, CancellationToken ct)
    {
        if (root.Player is null) root.ShowPlayer(create(request));
        return Task.CompletedTask;
    }
}
