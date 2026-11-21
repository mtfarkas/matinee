namespace Matinee.App.Features.Cards;

/// <summary>
/// Offset math for a horizontal card row. Card <c>i</c> spans <c>[i*step, i*step + itemWidth]</c>
/// where <c>step = itemWidth + spacing</c>. <c>extent</c> is the scrollable content width and every
/// returned offset is clamped to <c>[0, max(0, extent - viewport)]</c>. Arrow moves snap to card starts.
/// </summary>
public static class RowScroll
{
    private const double Epsilon = 0.5;

    /// <summary>Offset that puts card <paramref name="index"/> at the left edge of the viewport.</summary>
    public static double FocusOffset(int index, double itemWidth, double spacing, double viewport, double extent)
    {
        var step = itemWidth + spacing;
        return Clamp(index * step, viewport, extent);
    }

    /// <summary>Offset that brings the first card not fully visible to the left edge.</summary>
    public static double Forward(double offset, double viewport, double extent, double itemWidth, double spacing)
    {
        var step = itemWidth + spacing;
        var end = offset + viewport;

        // Smallest card index whose right edge lies beyond the viewport's right edge.
        var index = Math.Max(0, (int)Math.Floor((end + Epsilon - itemWidth) / step) + 1);
        var target = index * step;

        // A card wider than the viewport would stall here; advance to the next card start instead.
        if (target <= offset + Epsilon)
            target = (Math.Floor(offset / step) + 1) * step;

        return Clamp(target, viewport, extent);
    }

    /// <summary>Offset that brings the last card hidden to the left of the viewport fully into view.</summary>
    public static double Back(double offset, double viewport, double extent, double itemWidth, double spacing)
    {
        if (offset <= Epsilon)
            return 0;

        var step = itemWidth + spacing;

        // Last card whose start lies before the current offset.
        var last = (int)Math.Ceiling(offset / step - Epsilon / step) - 1;

        // Smallest start that keeps that card in view; capped at `last` so a card wider than the viewport still moves.
        var needed = (int)Math.Max(0, Math.Ceiling((last * step + itemWidth - viewport) / step));
        var index = Math.Min(last, needed);

        return Clamp(index * step, viewport, extent);
    }

    /// <summary>True when the row is scrolled away from its start.</summary>
    public static bool CanGoBack(double offset) => offset > Epsilon;

    /// <summary>True when content remains beyond the right edge of the viewport.</summary>
    public static bool CanGoForward(double offset, double viewport, double extent) =>
        offset + viewport < extent - Epsilon;

    private static double Clamp(double value, double viewport, double extent) =>
        Math.Clamp(value, 0, Math.Max(0, extent - viewport));
}
