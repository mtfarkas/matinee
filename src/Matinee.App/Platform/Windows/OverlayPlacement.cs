using Avalonia;

namespace Matinee.App.Platform.Windows;

/// <summary>Where the controls overlay goes, in physical screen pixels: the main window's client area below the title
/// bar. Physical pixels avoid any DIP conversion between two windows that can sit on monitors with different DPI.</summary>
public static class OverlayPlacement
{
    public static PixelRect Compute(PixelPoint clientOrigin, PixelSize clientSize, double topInsetDip, double scaling)
    {
        var inset = Math.Min((int)Math.Round(topInsetDip * scaling), clientSize.Height);
        return new PixelRect(clientOrigin.X, clientOrigin.Y + inset, clientSize.Width, clientSize.Height - inset);
    }
}
