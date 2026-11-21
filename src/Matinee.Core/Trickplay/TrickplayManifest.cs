namespace Matinee.Core.Trickplay;

/// <summary>The server's own trickplay images for one width: tile sheets of <see cref="TileWidth"/> ×
/// <see cref="TileHeight"/> thumbnails, one every <see cref="Interval"/>.</summary>
public sealed record TrickplayManifest(int Width, int Height, int TileWidth, int TileHeight, int ThumbnailCount, TimeSpan Interval)
{
    /// <summary>The tile sheet holding the thumbnail for <paramref name="position"/>, and the thumbnail's top-left
    /// corner in it. Positions outside the file clamp to the first or last thumbnail.</summary>
    public (int TileIndex, int X, int Y) CellFor(TimeSpan position)
    {
        var n = Interval <= TimeSpan.Zero ? 0 : (int)Math.Clamp(Math.Floor(position / Interval), 0, Math.Max(0, ThumbnailCount - 1));
        var perTile = Math.Max(1, TileWidth * TileHeight);
        var cell = n % perTile;
        return (n / perTile, cell % TileWidth * Width, cell / TileWidth * Height);
    }

    /// <summary>Whether the thumbnails for two positions are on one tile sheet (one fetch and decode serves both).</summary>
    public bool SameSheet(TimeSpan a, TimeSpan b) => CellFor(a).TileIndex == CellFor(b).TileIndex;
}
