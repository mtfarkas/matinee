namespace Matinee.App.Features.Player;

public enum MediaCommandSource
{
    /// <summary>A key the player's window received.</summary>
    Keyboard,
    /// <summary>Windows' media controls: the media flyout, the lock screen, a headset, the taskbar buttons.</summary>
    System,
}

/// <summary>
/// Drops a media command that arrives from the other source within <see cref="Window"/> of the same command, so a media
/// key that reaches both the focused window and Windows' media controls acts once. Play, pause and toggle count as one
/// command. A dropped press doesn't extend the window. Called on the UI thread.
/// </summary>
public sealed class MediaCommandGate(TimeProvider time)
{
    public static readonly TimeSpan Window = TimeSpan.FromMilliseconds(500);

    private readonly Dictionary<PlayerCommand, (MediaCommandSource Source, long At)> _last = [];

    public bool Allow(PlayerCommand command, MediaCommandSource source)
    {
        var key = command is PlayerCommand.Play or PlayerCommand.Pause ? PlayerCommand.TogglePause : command;
        var now = time.GetTimestamp();
        if (_last.TryGetValue(key, out var last) && last.Source != source && time.GetElapsedTime(last.At, now) < Window)
            return false;
        _last[key] = (source, now);
        return true;
    }
}
