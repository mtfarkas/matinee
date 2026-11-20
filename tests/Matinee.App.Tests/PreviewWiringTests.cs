using Matinee.Core;
using Matinee.Core.Trickplay;

namespace Matinee.App.Tests;

public sealed class PreviewWiringTests
{
    private static PlaybackSource Source(TrickplayManifest? trickplay) =>
        ShellFixture.Source("e1") with { Duration = TimeSpan.FromMinutes(24), Trickplay = trickplay };

    [Fact]
    public void ServerTilesUseTheirInterval()
    {
        var slots = AppServices.SlotsFor(Source(new TrickplayManifest(320, 180, 10, 10, 360, TimeSpan.FromSeconds(4))));
        Assert.Equal(new PreviewSlots(TimeSpan.FromMinutes(24), TimeSpan.FromSeconds(4)), slots);
    }

    [Fact]
    public void FramesMatineeMakesAreTenSecondsApart()
    {
        var slots = AppServices.SlotsFor(Source(null));
        Assert.Equal(new PreviewSlots(TimeSpan.FromMinutes(24), TimeSpan.FromSeconds(10)), slots);
        Assert.Equal(144, slots.Count);
    }
}
