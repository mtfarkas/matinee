namespace Matinee.Core;

public enum MediaItemKind { Movie, Series, Season, Episode, Collection, Other }

/// <summary><see cref="Poster"/> is 2:3, <see cref="Landscape"/> 16:9 (episode screenshot or thumb).
/// <see cref="SeasonId"/> and <see cref="SeasonName"/> are set for episodes only.</summary>
public sealed record MediaItem(
    string Id,
    string Name,
    MediaItemKind Kind,
    string? SeriesId,
    string? SeriesName,
    int? SeasonNumber,
    int? EpisodeNumber,
    TimeSpan? Runtime,
    TimeSpan? ResumePosition,
    bool Played,
    ImageRef? Poster = null,
    ImageRef? Landscape = null,
    ImageRef? Backdrop = null,
    bool IsFavorite = false,
    string? SeasonId = null,
    string? SeasonName = null,
    string? Overview = null);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);

public enum ImageKind { Primary, Backdrop, Thumb }

/// <summary>An image the server listed for an item. <see cref="Tag"/> changes whenever the image changes,
/// so it doubles as a cache key. Only created when the server gave a tag: no ref, no request.</summary>
public sealed record ImageRef(string ItemId, ImageKind Kind, string Tag);
