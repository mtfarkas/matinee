using Matinee.Core.Tracks;

namespace Matinee.Core.Playback;

/// <summary>
/// Turns "play this item" into a <see cref="PlayRequest"/>: episodes use their series' remembered tracks, movies only
/// the global defaults (read each time, so a settings change applies to the next play).
/// </summary>
public sealed class PlaybackPlanner(IMediaServer server, TrackMemoryStore memory, Func<TrackPreference> defaults)
{
    public async Task<PlayRequest> PlanAsync(MediaItem item, ResumeChoice resume, CancellationToken ct)
    {
        var source = await server.GetPlaybackSourceAsync(item.Id, ct).ConfigureAwait(false);
        return Plan(item, source, resume);
    }

    /// <summary>For callers that already have the source (the details page).</summary>
    public PlayRequest Plan(MediaItem item, PlaybackSource source, ResumeChoice resume)
    {
        var remembered = item is { Kind: MediaItemKind.Episode, SeriesId: { Length: > 0 } seriesId } ? memory.Get(seriesId) : null;
        var tracks = TrackSelector.Select(source.AudioTracks, source.SubtitleTracks, remembered, defaults());
        var start = resume == ResumeChoice.Resume ? item.ResumePosition ?? TimeSpan.Zero : TimeSpan.Zero;
        return new PlayRequest(item, source, tracks, start);
    }
}
