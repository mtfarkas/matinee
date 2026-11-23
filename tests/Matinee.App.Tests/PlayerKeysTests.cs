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
    [InlineData(Key.MediaNextTrack, PlayerCommand.NextEpisode)]
    [InlineData(Key.MediaStop, PlayerCommand.Stop)]
    [InlineData(Key.MediaPreviousTrack, PlayerCommand.Restart)]
    [InlineData(Key.I, PlayerCommand.ToggleInfo)]
    public void KeysMapToCommands(Key key, PlayerCommand expected) => Assert.Equal(expected, PlayerKeys.Map(key, KeyModifiers.None));

    [Fact]
    public void ShiftNIsNextEpisode()
    {
        Assert.Equal(PlayerCommand.NextEpisode, PlayerKeys.Map(Key.N, KeyModifiers.Shift));
        Assert.Null(PlayerKeys.Map(Key.N, KeyModifiers.None));
    }

    [Fact]
    public void AltLeftIsBack() => Assert.Equal(PlayerCommand.Back, PlayerKeys.Map(Key.Left, KeyModifiers.Alt));

    [Fact]
    public void UnmappedKeyIsNull()
    {
        Assert.Null(PlayerKeys.Map(Key.A, KeyModifiers.None));
        Assert.Null(PlayerKeys.Map(Key.F, KeyModifiers.Control));
        Assert.Null(PlayerKeys.Map(Key.Right, KeyModifiers.Alt));
    }

    [Theory]
    [InlineData(Key.Z, KeyModifiers.None, PlayerCommand.SubtitleDelayDown)]
    [InlineData(Key.X, KeyModifiers.None, PlayerCommand.SubtitleDelayUp)]
    [InlineData(Key.Z, KeyModifiers.Control, PlayerCommand.AudioDelayDown)]
    [InlineData(Key.X, KeyModifiers.Control, PlayerCommand.AudioDelayUp)]
    public void DelayKeysMap(Key key, KeyModifiers modifiers, PlayerCommand expected) =>
        Assert.Equal(expected, PlayerKeys.Map(key, modifiers));

    [Fact]
    public void OtherModifiersOnDelayKeysAreUnmapped()
    {
        Assert.Null(PlayerKeys.Map(Key.Z, KeyModifiers.Shift));
        Assert.Null(PlayerKeys.Map(Key.X, KeyModifiers.Alt));
        Assert.Null(PlayerKeys.Map(Key.X, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Null(PlayerKeys.Map(Key.M, KeyModifiers.Control));
    }

    [Theory]
    [InlineData(Key.MediaPlayPause, true)]
    [InlineData(Key.MediaNextTrack, true)]
    [InlineData(Key.MediaPreviousTrack, true)]
    [InlineData(Key.MediaStop, true)]
    [InlineData(Key.Space, false)]
    [InlineData(Key.N, false)]
    public void MediaKeysAreKnown(Key key, bool expected) => Assert.Equal(expected, PlayerKeys.IsMediaKey(key));
}
