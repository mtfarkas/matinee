using Avalonia.Input;

namespace Matinee.App.Features.Player;

public enum PlayerCommand
{
    TogglePause, SeekBack, SeekForward, VolumeUp, VolumeDown, ToggleMute, ToggleFullscreen, Escape, Back,
    SubtitleDelayDown, SubtitleDelayUp, AudioDelayDown, AudioDelayUp, NextEpisode,
}

/// <summary>The player's keyboard map. Keys with modifiers are left alone (Alt+Tab, Ctrl+…), except Alt+Left, which is
/// "back" everywhere in the app and closes the player, Ctrl+Z / Ctrl+X, the audio delay, and Shift+N, the next episode.</summary>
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
            Key.Left => PlayerCommand.SeekBack,
            Key.Right => PlayerCommand.SeekForward,
            Key.Up => PlayerCommand.VolumeUp,
            Key.Down => PlayerCommand.VolumeDown,
            Key.M => PlayerCommand.ToggleMute,
            Key.F or Key.F11 => PlayerCommand.ToggleFullscreen,
            Key.Escape => PlayerCommand.Escape,
            Key.Z => PlayerCommand.SubtitleDelayDown,
            Key.X => PlayerCommand.SubtitleDelayUp,
            _ => null,
        },
        _ => null,
    };
}
