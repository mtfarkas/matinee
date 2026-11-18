using Avalonia.Input;

namespace Matinee.App.Features.Player;

public enum PlayerCommand { TogglePause, SeekBack, SeekForward, VolumeUp, VolumeDown, ToggleMute, ToggleFullscreen, Escape, Back }

/// <summary>The player's keyboard map. Keys with modifiers are left alone (Alt+Tab, Ctrl+…), except Alt+Left, which is
/// "back" everywhere in the app and closes the player.</summary>
public static class PlayerKeys
{
    public static PlayerCommand? Map(Key key, KeyModifiers modifiers) =>
        modifiers == KeyModifiers.Alt && key == Key.Left ? PlayerCommand.Back :
        modifiers != KeyModifiers.None ? null : key switch
    {
        Key.Space or Key.K or Key.MediaPlayPause => PlayerCommand.TogglePause,
        Key.Left => PlayerCommand.SeekBack,
        Key.Right => PlayerCommand.SeekForward,
        Key.Up => PlayerCommand.VolumeUp,
        Key.Down => PlayerCommand.VolumeDown,
        Key.M => PlayerCommand.ToggleMute,
        Key.F or Key.F11 => PlayerCommand.ToggleFullscreen,
        Key.Escape => PlayerCommand.Escape,
        _ => null,
    };
}
