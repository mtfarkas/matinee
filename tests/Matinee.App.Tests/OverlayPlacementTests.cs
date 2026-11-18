using Avalonia;
using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

public class OverlayPlacementTests
{
    [Fact]
    public void CoversClientBelowTitleBar() =>
        Assert.Equal(new PixelRect(100, 260, 1920, 1140),
            OverlayPlacement.Compute(new PixelPoint(100, 200), new PixelSize(1920, 1200), topInsetDip: 40, scaling: 1.5));

    [Fact]
    public void FullscreenCoversWholeClient() =>
        Assert.Equal(new PixelRect(0, 0, 2560, 1440),
            OverlayPlacement.Compute(new PixelPoint(0, 0), new PixelSize(2560, 1440), topInsetDip: 0, scaling: 1.0));

    [Fact]
    public void TinyClientNeverGivesNegativeSize() =>
        Assert.Equal(new PixelRect(0, 30, 800, 0),
            OverlayPlacement.Compute(new PixelPoint(0, 0), new PixelSize(800, 30), topInsetDip: 40, scaling: 1.0));
}
