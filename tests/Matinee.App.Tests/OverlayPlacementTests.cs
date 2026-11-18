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

    [Fact]
    public void MaximizedWindowSkipsTheOffScreenMargin() =>
        // Maximized with an extended client area: the client rect overhangs the screen by the resize frame.
        Assert.Equal(new PixelRect(0, 50, 2560, 1319),
            OverlayPlacement.Compute(new PixelPoint(-10, -10), new PixelSize(2580, 1389), topInsetDip: 40, scaling: 1.25,
                offScreenMargin: new Thickness(8)));
}
