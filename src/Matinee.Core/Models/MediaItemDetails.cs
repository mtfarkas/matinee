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

    /// <summary>The first tagline ("Silence is survival."), if any.</summary>
    public string? Tagline { get; init; }

    /// <summary>The audience rating, out of 10.</summary>
    public double? CommunityRating { get; init; }

    /// <summary>The critics' score, as a percentage.</summary>
    public int? CriticRating { get; init; }

    public IReadOnlyList<string> Studios { get; init; } = [];

    /// <summary>Cast first, in the server's order, then directors and writers.</summary>
    public IReadOnlyList<Person> People { get; init; } = [];

    /// <summary>How many trailer files sit next to the item (fetched with <see cref="IMediaServer.GetLocalTrailersAsync"/>).</summary>
    public int LocalTrailerCount { get; init; }

    /// <summary>Trailers on the web (YouTube, say): absolute http or https links only.</summary>
    public IReadOnlyList<Uri> RemoteTrailers { get; init; } = [];
}
