namespace Matinee.Core;

/// <summary>Everything needed to direct-play one version (media source) of an item. <see cref="StreamUri"/> never
/// carries the token; <see cref="RequestHeaders"/> does. <see cref="Version"/> describes the file for a version picker.</summary>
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
    Matinee.Core.Trickplay.TrickplayManifest? Trickplay = null,
    MediaVersion? Version = null);

/// <summary>What tells one version of an item from another: the server's name for it (often null for the only
/// version), the first video stream's size, codec and dynamic range ("SDR", "HDR10", "DOVI", ...), and the file.</summary>
public sealed record MediaVersion(
    string? Name,
    int? Width,
    int? Height,
    string? VideoCodec,
    string? VideoRange,
    long? Size,
    string? Container);

public sealed record PlaybackReport(
    string ItemId,
    string MediaSourceId,
    TimeSpan Position,
    bool IsPaused,
    int? AudioIndex,
    int? SubtitleIndex);
