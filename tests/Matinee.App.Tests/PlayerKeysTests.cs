using Avalonia.Input;
using Matinee.App.Features.Player;

namespace Matinee.App.Tests;

public class PlayerKeysTests
{
    [Theory]
    [InlineData(Key.Space, PlayerCommand.TogglePause)]
    [InlineData(Key.K, PlayerCommand.TogglePause)]
    [InlineData(Key.MediaPlayPause, PlayerCommand.TogglePause)]
    [InlineData(Key.Left, PlayerCommand.SeekBack)]
    [InlineData(Key.Right, PlayerCommand.SeekForward)]
    [InlineData(Key.Up, PlayerCommand.VolumeUp)]
    [InlineData(Key.Down, PlayerCommand.VolumeDown)]
    [InlineData(Key.M, PlayerCommand.ToggleMute)]
    [InlineData(Key.F, PlayerCommand.ToggleFullscreen)]
    [InlineData(Key.F11, PlayerCommand.ToggleFullscreen)]
    [InlineData(Key.Escape, PlayerCommand.Escape)]
    public void KeysMapToCommands(Key key, PlayerCommand expected) => Assert.Equal(expected, PlayerKeys.Map(key, KeyModifiers.None));

    [Fact]
    public void AltLeftIsBack() => Assert.Equal(PlayerCommand.Back, PlayerKeys.Map(Key.Left, KeyModifiers.Alt));

    [Fact]
    public void UnmappedKeyIsNull()
    {
        Assert.Null(PlayerKeys.Map(Key.A, KeyModifiers.None));
        Assert.Null(PlayerKeys.Map(Key.F, KeyModifiers.Control));
        Assert.Null(PlayerKeys.Map(Key.Right, KeyModifiers.Alt));
    }
}
