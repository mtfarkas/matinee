namespace Matinee.Core;

/// <summary>Everything needed to direct-play one item. <see cref="StreamUri"/> never carries the token;
/// <see cref="RequestHeaders"/> does.</summary>
public sealed record PlaybackSource(
    string ItemId,
    string MediaSourceId,
    Uri StreamUri,
    IReadOnlyDictionary<string, string> RequestHeaders,
    long? Bitrate,
    TimeSpan Duration,
    IReadOnlyList<AudioTrack> AudioTracks,
    IReadOnlyList<SubtitleTrack> SubtitleTracks,
    IReadOnlyList<Chapter> Chapters,
    Matinee.Core.Trickplay.TrickplayManifest? Trickplay = null);

public sealed record PlaybackReport(
    string ItemId,
    string MediaSourceId,
    TimeSpan Position,
    bool IsPaused,
    int? AudioIndex,
    int? SubtitleIndex);
