namespace Matinee.Jellyfin.Dto;

internal sealed record ItemDto(
    string Id,
    string? Name,
    string? Type,
    string? CollectionType,
    string? SeriesId,
    string? SeriesName,
    int? ParentIndexNumber,
    int? IndexNumber,
    long? RunTimeTicks,
    UserItemDataDto? UserData);

internal sealed record UserItemDataDto(long PlaybackPositionTicks, bool Played);

internal sealed record ItemsResultDto(IReadOnlyList<ItemDto>? Items, int TotalRecordCount);
