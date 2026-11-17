namespace Matinee.Core;

/// <summary>What a details page shows. <see cref="Source"/> is null for series and seasons, and for items with no
/// playable file.</summary>
public sealed record MediaItemDetails(
    MediaItem Item,
    string? Overview,
    int? Year,
    IReadOnlyList<string> Genres,
    string? OfficialRating,
    PlaybackSource? Source);
