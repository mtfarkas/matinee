using Matinee.Core.Playback;

namespace Matinee.Core.Tests;

public class PlayerVolumeTests
{
    [Theory]
    [InlineData(100, 1, 105)]
    [InlineData(97, 1, 100)]
    [InlineData(103, 1, 105)]
    [InlineData(100, -1, 95)]
    [InlineData(103, -1, 100)]
    [InlineData(97, -1, 95)]
    [InlineData(147, 1, 150)]
    [InlineData(150, 1, 150)]
    [InlineData(2, -1, 0)]
    [InlineData(0, -1, 0)]
    public void StepLandsOnTheNextMultipleOfFive(int volume, int direction, int expected) =>
        Assert.Equal(expected, PlayerVolume.Step(volume, direction));

    [Theory]
    [InlineData(97, 100)]
    [InlineData(103, 100)]
    [InlineData(100, 100)]
    [InlineData(96, 96)]
    [InlineData(104, 104)]
    [InlineData(40, 40)]
    public void SnapToNormalOnlyNearHundred(int volume, int expected) =>
        Assert.Equal(expected, PlayerVolume.SnapToNormal(volume));
}
