namespace Matinee.Core;

/// <summary>What a details page shows. <see cref="Source"/> is the default version (the server's first) and is null for
/// series and seasons, and for items with no playable file. <see cref="Versions"/> lists every version, in the server's
/// order, when the server sent them.</summary>
public sealed record MediaItemDetails(
    MediaItem Item,
    string? Overview,
    int? Year,
    IReadOnlyList<string> Genres,
    string? OfficialRating,
    PlaybackSource? Source,
    IReadOnlyList<PlaybackSource>? Versions = null)
{
    /// <summary>Every version that can be played: <see cref="Versions"/>, or just <see cref="Source"/>.</summary>
    public IReadOnlyList<PlaybackSource> Playable => Versions is { Count: > 0 } all ? all : Source is null ? [] : [Source];
}
