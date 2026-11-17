using Matinee.Core;
using Matinee.Jellyfin.Dto;

namespace Matinee.Jellyfin.Mapping;

internal static class ItemMapper
{
    // Library types the v1 player doesn't support are hidden from the rail.
    private static readonly HashSet<string> UnsupportedCollections =
        // boxsets: v1 has no collection screen, and its BoxSet items would open as an empty grid.
        new(["music", "photos", "musicvideos", "books", "livetv", "playlists", "boxsets"], StringComparer.OrdinalIgnoreCase);

    public static MediaLibrary? ToLibrary(ItemDto dto)
    {
        var type = dto.CollectionType;
        if (type is not null && UnsupportedCollections.Contains(type)) return null;
        var kind = type?.ToLowerInvariant() switch
        {
            "movies" => LibraryKind.Movies,
            "tvshows" => LibraryKind.Shows,
            _ => LibraryKind.Other,
        };
        return new MediaLibrary(dto.Id, dto.Name ?? "", kind);
    }

    public static MediaItem ToItem(ItemDto dto) => new(
        dto.Id,
        dto.Name ?? "",
        KindOf(dto.Type),
        dto.SeriesId,
        dto.SeriesName,
        dto.ParentIndexNumber,
        dto.IndexNumber,
        dto.RunTimeTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
        dto.UserData is { PlaybackPositionTicks: > 0 } data ? TimeSpan.FromTicks(data.PlaybackPositionTicks) : null,
        dto.UserData?.Played ?? false);

    public static IReadOnlyList<MediaItem> ToItems(IEnumerable<ItemDto>? dtos) => dtos?.Select(ToItem).ToList() ?? [];

    /// <summary>Maps an item with its first media source to a direct-play source. The token goes only into
    /// <paramref name="authorizationHeader"/>; no URI built here carries it.</summary>
    public static PlaybackSource ToPlaybackSource(ItemFullDto dto, Uri server, string authorizationHeader)
    {
        var source = dto.MediaSources is { Count: > 0 } sources
            ? sources[0]
            : throw new InvalidDataException($"Item {dto.Id} has no media sources.");
        var streams = source.MediaStreams ?? [];
        var itemId = Uri.EscapeDataString(dto.Id);
        var sourceId = Uri.EscapeDataString(source.Id);

        var audio = streams
            .Where(s => s.Type == "Audio")
            .Select(s => new AudioTrack(s.Index, LanguageCodes.Normalize(s.Language), s.DisplayTitle ?? s.Title, s.IsDefault))
            .ToList();
        var subtitles = streams
            .Where(s => s.Type == "Subtitle")
            .Select(s => new SubtitleTrack(s.Index, LanguageCodes.Normalize(s.Language), s.DisplayTitle ?? s.Title,
                s.IsDefault, s.IsForced, s.IsExternal,
                s.IsExternal ? ExternalSubtitleUri(server, itemId, sourceId, s) : null))
            .ToList();
        var chapters = (dto.Chapters ?? [])
            .Select(c => new Chapter(c.Name, TimeSpan.FromTicks(c.StartPositionTicks)))
            .ToList();

        return new PlaybackSource(
            dto.Id,
            source.Id,
            new Uri(server, $"Videos/{itemId}/stream?static=true&mediaSourceId={sourceId}"),
            new Dictionary<string, string> { ["Authorization"] = authorizationHeader },
            source.Bitrate,
            TimeSpan.FromTicks(dto.RunTimeTicks ?? source.RunTimeTicks ?? 0),
            audio,
            subtitles,
            chapters);
    }

    public static SkipSegment? ToSegment(MediaSegmentDto dto)
    {
        SegmentKind? kind = dto.Type switch
        {
            "Intro" => SegmentKind.Intro,
            "Outro" => SegmentKind.Outro,
            _ => null, // Recap, Preview, Commercial, Unknown
        };
        return kind is null ? null : new SkipSegment(kind.Value, TimeSpan.FromTicks(dto.StartTicks), TimeSpan.FromTicks(dto.EndTicks));
    }

    public static PlaybackReportDto ToReportDto(PlaybackReport report) => new(
        report.ItemId,
        report.MediaSourceId,
        report.Position.Ticks,
        report.IsPaused,
        report.AudioIndex,
        report.SubtitleIndex ?? -1,
        "DirectPlay",
        CanSeek: true);

    /// <summary>The server's DeliveryUrl when present (with any ApiKey/api_key query parameter removed, since the
    /// token travels in the header), otherwise the standard subtitle stream path.</summary>
    private static Uri ExternalSubtitleUri(Uri server, string itemId, string sourceId, MediaStreamDto stream)
    {
        if (!string.IsNullOrEmpty(stream.DeliveryUrl))
            return new Uri(server, StripTokenParameters(stream.DeliveryUrl).TrimStart('/'));
        var format = stream.Codec?.ToLowerInvariant() switch
        {
            null or "" or "subrip" => "srt",
            var codec => codec,
        };
        return new Uri(server, $"Videos/{itemId}/{sourceId}/Subtitles/{stream.Index}/0/Stream.{Uri.EscapeDataString(format)}");
    }

    private static string StripTokenParameters(string url)
    {
        var q = url.IndexOf('?', StringComparison.Ordinal);
        if (q < 0) return url;
        var kept = url[(q + 1)..]
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p =>
            {
                var key = p.Split('=', 2)[0];
                return !key.Equals("ApiKey", StringComparison.OrdinalIgnoreCase) && !key.Equals("api_key", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();
        return kept.Count == 0 ? url[..q] : url[..q] + "?" + string.Join('&', kept);
    }

    private static MediaItemKind KindOf(string? type) => type switch
    {
        "Movie" => MediaItemKind.Movie,
        "Series" => MediaItemKind.Series,
        "Season" => MediaItemKind.Season,
        "Episode" => MediaItemKind.Episode,
        _ => MediaItemKind.Other,
    };
}
