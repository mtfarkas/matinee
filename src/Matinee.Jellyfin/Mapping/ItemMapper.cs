using Matinee.Core;
using Matinee.Jellyfin.Dto;

namespace Matinee.Jellyfin.Mapping;

internal static class ItemMapper
{
    // Library types the v1 player doesn't support are hidden from the rail.
    private static readonly HashSet<string> UnsupportedCollections =
        new(["music", "photos", "musicvideos", "books", "livetv", "playlists"], StringComparer.OrdinalIgnoreCase);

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

    private static MediaItemKind KindOf(string? type) => type switch
    {
        "Movie" => MediaItemKind.Movie,
        "Series" => MediaItemKind.Series,
        "Season" => MediaItemKind.Season,
        "Episode" => MediaItemKind.Episode,
        _ => MediaItemKind.Other,
    };
}
