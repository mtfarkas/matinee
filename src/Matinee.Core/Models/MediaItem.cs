namespace Matinee.Core;

public enum MediaItemKind { Movie, Series, Season, Episode, Other }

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
    bool Played);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);

public enum ImageKind { Primary, Backdrop, Thumb }
