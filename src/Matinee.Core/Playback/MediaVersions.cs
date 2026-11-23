namespace Matinee.Core.Playback;

/// <summary>Picks among the versions of an item.</summary>
public static class MediaVersions
{
    /// <summary>The version most like <paramref name="like"/> (the one playing before, on another item): the same server
    /// name, then the same height and dynamic range, then the tallest that isn't taller. Without a hint, or with nothing
    /// to go on, the server's first.</summary>
    public static PlaybackSource Closest(IReadOnlyList<PlaybackSource> sources, PlaybackSource? like)
    {
        if (sources.Count == 0) throw new ArgumentException("No versions to choose from.", nameof(sources));
        if (like?.Version is not { } hint) return sources[0];

        if (hint.Name is { Length: > 0 } name
            && sources.FirstOrDefault(s => string.Equals(s.Version?.Name, name, StringComparison.OrdinalIgnoreCase)) is { } named)
            return named;
        if (hint.Height is not { } height) return sources[0];
        if (sources.FirstOrDefault(s => s.Version?.Height == height
                && string.Equals(s.Version.VideoRange, hint.VideoRange, StringComparison.OrdinalIgnoreCase)) is { } same)
            return same;
        return sources
            .Where(s => s.Version?.Height is { } h && h <= height)
            .OrderByDescending(s => s.Version!.Height)
            .FirstOrDefault() ?? sources[0];
    }
}
