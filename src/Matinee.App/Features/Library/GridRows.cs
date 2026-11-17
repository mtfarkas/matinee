namespace Matinee.App.Features.Library;

public sealed record GridRow(int Index, int Start, int Count);

/// <summary>Splits a grid into rows so a vertical VirtualizingStackPanel realizes only the visible ones.</summary>
public static class GridRows
{
    public static int Columns(double availableWidth, double cardWidth, double gap) =>
        Math.Max(1, (int)Math.Floor((availableWidth + gap) / (cardWidth + gap)));

    public static IReadOnlyList<GridRow> Build(int count, int columns)
    {
        var rows = new List<GridRow>((count + columns - 1) / columns);
        for (var start = 0; start < count; start += columns)
            rows.Add(new GridRow(rows.Count, start, Math.Min(columns, count - start)));
        return rows;
    }
}
