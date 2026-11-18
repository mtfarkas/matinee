using Avalonia;

namespace Matinee.App.Platform.Windows;

/// <summary>Where the controls overlay goes, in physical screen pixels: the main window's client area below the title
/// bar. Physical pixels avoid any DIP conversion between two windows that can sit on monitors with different DPI.</summary>
public static class OverlayPlacement
{
    /// <param name="offScreenMargin">The part of the client area outside the screen (DIPs). A maximized window with an
    /// extended client area overhangs the screen by its resize frame; Avalonia insets its content by this much
    /// (<c>Window.OffScreenMargin</c>), so the overlay must too, or it would start inside the title bar.</param>
    public static PixelRect Compute(PixelPoint clientOrigin, PixelSize clientSize, double topInsetDip, double scaling,
        Thickness offScreenMargin = default)
    {
        int Px(double dip) => (int)Math.Round(dip * scaling);
        var (left, top, right, bottom) = (Px(offScreenMargin.Left), Px(offScreenMargin.Top), Px(offScreenMargin.Right), Px(offScreenMargin.Bottom));
        var width = Math.Max(0, clientSize.Width - left - right);
        var height = Math.Max(0, clientSize.Height - top - bottom);
        var inset = Math.Min(Px(topInsetDip), height);
        return new PixelRect(clientOrigin.X + left, clientOrigin.Y + top + inset, width, height - inset);
    }
}
