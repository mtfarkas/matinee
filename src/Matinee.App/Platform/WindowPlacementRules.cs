using Avalonia.Controls;
using Matinee.Core.Settings;

namespace Matinee.App.Platform;

/// <summary>A screen's working area (without the taskbar), in screen pixels.</summary>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height);

/// <summary>Where a saved window may open again.</summary>
public static class WindowPlacementRules
{
    private const int TitleBarHeight = 40, MinVisibleWidth = 100, MinVisibleHeight = 20;

    /// <summary>
    /// Keeps the saved position when enough of the title bar (the top 40 px) is on a connected screen to grab it: at
    /// least 100 × 20 px, moving it only as far as needed to lie fully on that screen. Otherwise the window goes to the
    /// centre of the primary screen. Either way it's never larger
    /// than the working area it ends up on.
    /// </summary>
    public static WindowPlacement Fit(WindowPlacement saved, IReadOnlyList<ScreenArea> workingAreas, ScreenArea primary)
    {
        var titleBar = (X: saved.X, Y: saved.Y, Width: saved.Width, Height: TitleBarHeight);
        ScreenArea? best = null;
        var bestWidth = 0;
        foreach (var area in workingAreas)
        {
            var width = Overlap(titleBar.X, titleBar.Width, area.X, area.Width);
            var height = Overlap(titleBar.Y, titleBar.Height, area.Y, area.Height);
            if (width >= MinVisibleWidth && height >= MinVisibleHeight && width > bestWidth)
            {
                best = area;
                bestWidth = width;
            }
        }

        if (best is { } target)
        {
            // Stays on that screen, moved only as far as needed to fit inside its working area.
            var width = Math.Min(saved.Width, target.Width);
            var height = Math.Min(saved.Height, target.Height);
            return saved with
            {
                X = Math.Clamp(saved.X, target.X, target.X + target.Width - width),
                Y = Math.Clamp(saved.Y, target.Y, target.Y + target.Height - height),
                Width = width,
                Height = height,
            };
        }

        var w = Math.Min(saved.Width, primary.Width);
        var h = Math.Min(saved.Height, primary.Height);
        return saved with { X = primary.X + (primary.Width - w) / 2, Y = primary.Y + (primary.Height - h) / 2, Width = w, Height = h };
    }

    private static int Overlap(int start, int length, int areaStart, int areaLength) =>
        Math.Max(0, Math.Min(start + length, areaStart + areaLength) - Math.Max(start, areaStart));

    /// <summary>Whether to save the window as maximized: it is now; or it's fullscreen and was maximized before; or it's
    /// minimized (closed from the taskbar) and was maximized when last shown.</summary>
    public static bool SavedAsMaximized(WindowState current, WindowState beforeFullscreen, WindowState lastShown) => current switch
    {
        WindowState.Maximized => true,
        WindowState.FullScreen => beforeFullscreen == WindowState.Maximized,
        WindowState.Minimized => lastShown == WindowState.Maximized,
        _ => false,
    };
}
