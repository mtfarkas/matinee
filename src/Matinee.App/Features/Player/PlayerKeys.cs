using Avalonia.Input;

namespace Matinee.App.Features.Player;

public enum PlayerCommand
{
    TogglePause, SeekBack, SeekForward, VolumeUp, VolumeDown, ToggleMute, ToggleFullscreen, Escape, Back,
    SubtitleDelayDown, SubtitleDelayUp, AudioDelayDown, AudioDelayUp, NextEpisode,
    /// <summary>Stop playback and close the player (media stop key, the flyout's stop).</summary>
    Stop,
    /// <summary>Back to the start of this video (media previous key, the flyout's previous).</summary>
    Restart,
    /// <summary>Resume / pause outright, not toggled (the media flyout says which).</summary>
    Play, Pause,
    /// <summary>Show or hide the playback info overlay (codecs, decoder, dropped frames).</summary>
    ToggleInfo,
}

/// <summary>The player's keyboard map. Keys with modifiers are left alone (Alt+Tab, Ctrl+…), except Alt+Left, which is
/// "back" everywhere in the app and closes the player, Ctrl+Z / Ctrl+X, the audio delay, and Shift+N, the next episode.
/// The media keys: play/pause, next track (next episode), stop, and previous track (restart this video; the player has
/// no previous episode).</summary>
public static class PlayerKeys
{
    public static PlayerCommand? Map(Key key, KeyModifiers modifiers) => modifiers switch
    {
        KeyModifiers.Alt when key == Key.Left => PlayerCommand.Back,
        KeyModifiers.Shift when key == Key.N => PlayerCommand.NextEpisode,
        KeyModifiers.Control => key switch
        {
            Key.Z => PlayerCommand.AudioDelayDown,
            Key.X => PlayerCommand.AudioDelayUp,
            _ => null,
        },
        KeyModifiers.None => key switch
        {
            Key.Space or Key.K or Key.MediaPlayPause => PlayerCommand.TogglePause,
            Key.MediaNextTrack => PlayerCommand.NextEpisode,
            Key.MediaStop => PlayerCommand.Stop,
            Key.MediaPreviousTrack => PlayerCommand.Restart,
            Key.Left => PlayerCommand.SeekBack,
            Key.Right => PlayerCommand.SeekForward,
            Key.Up => PlayerCommand.VolumeUp,
            Key.Down => PlayerCommand.VolumeDown,
            Key.M => PlayerCommand.ToggleMute,
            Key.F or Key.F11 => PlayerCommand.ToggleFullscreen,
            Key.Escape => PlayerCommand.Escape,
            Key.Z => PlayerCommand.SubtitleDelayDown,
            Key.X => PlayerCommand.SubtitleDelayUp,
            Key.I => PlayerCommand.ToggleInfo,
            _ => null,
        },
        _ => null,
    };

    /// <summary>The keyboard's media keys, which Windows' media controls may also deliver (see <see cref="MediaCommandGate"/>).</summary>
    public static bool IsMediaKey(Key key) =>
        key is Key.MediaPlayPause or Key.MediaNextTrack or Key.MediaPreviousTrack or Key.MediaStop;
}
