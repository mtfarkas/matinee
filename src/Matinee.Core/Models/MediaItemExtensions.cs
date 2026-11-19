namespace Matinee.Core;

public static class MediaItemExtensions
{
    /// <summary>The series whose track memory an item uses: an episode's series id, or null (movies, and an episode the
    /// server didn't tie to a series).</summary>
    public static string? SeriesKey(this MediaItem item) =>
        item is { Kind: MediaItemKind.Episode, SeriesId: { Length: > 0 } seriesId } ? seriesId : null;
}
