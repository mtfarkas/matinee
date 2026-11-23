namespace Matinee.Jellyfin.Dto;

internal sealed record MediaSourceDto(
    string Id,
    long? Bitrate,
    long? RunTimeTicks,
    IReadOnlyList<MediaStreamDto>? MediaStreams,
    string? Name = null,
    long? Size = null,
    string? Container = null);

internal sealed record MediaStreamDto(
    int Index,
    string? Type,
    string? Codec,
    string? Language,
    string? DisplayTitle,
    string? Title,
    bool IsDefault,
    bool IsForced,
    bool IsExternal,
    string? DeliveryUrl,
    int? Width = null,
    int? Height = null,
    string? VideoRange = null,
    string? VideoRangeType = null);

internal sealed record ChapterDto(long StartPositionTicks, string? Name);

internal sealed record MediaSegmentsResultDto(IReadOnlyList<MediaSegmentDto>? Items);

internal sealed record MediaSegmentDto(string? Type, long StartTicks, long EndTicks);

/// <summary>Body for /Sessions/Playing, /Progress and /Stopped.</summary>
internal sealed record PlaybackReportDto(
    string ItemId,
    string MediaSourceId,
    long PositionTicks,
    bool IsPaused,
    int? AudioStreamIndex,
    int SubtitleStreamIndex,
    string PlayMethod,
    bool CanSeek);
