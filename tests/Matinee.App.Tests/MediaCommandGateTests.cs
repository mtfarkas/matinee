using Matinee.App.Features.Player;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public class MediaCommandGateTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly MediaCommandGate _gate;

    public MediaCommandGateTests() => _gate = new MediaCommandGate(_time);

    [Fact]
    public void TheSameCommandFromTheOtherSourceSoonAfterIsDropped()
    {
        Assert.True(_gate.Allow(PlayerCommand.NextEpisode, MediaCommandSource.Keyboard));
        _time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.False(_gate.Allow(PlayerCommand.NextEpisode, MediaCommandSource.System));
    }

    [Fact]
    public void TheSameSourceRepeatingIsAllowed()
    {
        Assert.True(_gate.Allow(PlayerCommand.TogglePause, MediaCommandSource.Keyboard));
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(_gate.Allow(PlayerCommand.TogglePause, MediaCommandSource.Keyboard));
    }

    [Fact]
    public void TheOtherSourceIsAllowedAfterTheWindow()
    {
        Assert.True(_gate.Allow(PlayerCommand.Stop, MediaCommandSource.System));
        _time.Advance(TimeSpan.FromMilliseconds(600));
        Assert.True(_gate.Allow(PlayerCommand.Stop, MediaCommandSource.Keyboard));
    }

    [Theory]
    [InlineData(PlayerCommand.Play)]
    [InlineData(PlayerCommand.Pause)]
    [InlineData(PlayerCommand.TogglePause)]
    public void PlayPauseAndToggleCountAsOne(PlayerCommand fromWindows)
    {
        Assert.True(_gate.Allow(PlayerCommand.TogglePause, MediaCommandSource.Keyboard));
        Assert.False(_gate.Allow(fromWindows, MediaCommandSource.System));
    }

    [Fact]
    public void DifferentCommandsDontBlockEachOther()
    {
        Assert.True(_gate.Allow(PlayerCommand.TogglePause, MediaCommandSource.Keyboard));
        Assert.True(_gate.Allow(PlayerCommand.NextEpisode, MediaCommandSource.System));
        Assert.True(_gate.Allow(PlayerCommand.Restart, MediaCommandSource.Keyboard));
    }

    [Fact]
    public void ADroppedPressDoesntExtendTheWindow()
    {
        Assert.True(_gate.Allow(PlayerCommand.NextEpisode, MediaCommandSource.Keyboard));
        _time.Advance(TimeSpan.FromMilliseconds(400));
        Assert.False(_gate.Allow(PlayerCommand.NextEpisode, MediaCommandSource.System));
        _time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(_gate.Allow(PlayerCommand.NextEpisode, MediaCommandSource.System));
    }
}
