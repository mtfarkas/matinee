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
    /// least 100 × 20 px. Otherwise the window goes to the centre of the primary screen. Either way it's never larger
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
            return saved with { Width = Math.Min(saved.Width, target.Width), Height = Math.Min(saved.Height, target.Height) };

        var w = Math.Min(saved.Width, primary.Width);
        var h = Math.Min(saved.Height, primary.Height);
        return saved with { X = primary.X + (primary.Width - w) / 2, Y = primary.Y + (primary.Height - h) / 2, Width = w, Height = h };
    }

    private static int Overlap(int start, int length, int areaStart, int areaLength) =>
        Math.Max(0, Math.Min(start + length, areaStart + areaLength) - Math.Max(start, areaStart));
}
