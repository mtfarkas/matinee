namespace Matinee.Core;

/// <summary>A media server (Jellyfin in v1; Emby/Plex later). Direct play only: no member ever asks for a transcode.</summary>
public interface IMediaServer
{
    Task<IReadOnlyList<MediaLibrary>> GetLibrariesAsync(CancellationToken ct);
    Task<IReadOnlyList<MediaItem>> GetNextUpAsync(int limit, CancellationToken ct);
    Task<IReadOnlyList<MediaItem>> GetResumeAsync(int limit, CancellationToken ct);
    Task<IReadOnlyList<MediaItem>> GetLatestAsync(string libraryId, int limit, CancellationToken ct);
    Task<PagedResult<MediaItem>> GetLibraryItemsAsync(MediaLibrary library, LibraryQuery query, int startIndex, int limit, CancellationToken ct);
    Task<PagedResult<MediaItem>> GetCollectionItemsAsync(string collectionId, LibraryQuery query, int startIndex, int limit, CancellationToken ct);
    Task<IReadOnlyList<MediaItem>> GetEpisodesAsync(string seriesId, CancellationToken ct);
    Task<IReadOnlyList<MediaItem>> GetSeasonsAsync(string seriesId, CancellationToken ct);
    Task<MediaItemDetails> GetItemDetailsAsync(string itemId, CancellationToken ct);
    Task<IReadOnlyList<MediaItem>> SearchAsync(string query, int limit, CancellationToken ct);
    /// <summary>Every version (media source) of an item, in the server's order, the default first. Throws
    /// <see cref="InvalidDataException"/> when there's none.</summary>
    Task<IReadOnlyList<PlaybackSource>> GetPlaybackSourcesAsync(string itemId, CancellationToken ct);
    Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string itemId, CancellationToken ct);
    Task<byte[]> GetTrickplayTileAsync(string itemId, string mediaSourceId, int width, int tileIndex, CancellationToken ct);
    Task SetPlayedAsync(string itemId, bool played, CancellationToken ct);
    Task SetFavoriteAsync(string itemId, bool favorite, CancellationToken ct);
    Task ReportPlaybackStartAsync(PlaybackReport report, CancellationToken ct);
    Task ReportPlaybackProgressAsync(PlaybackReport report, CancellationToken ct);
    Task ReportPlaybackStoppedAsync(PlaybackReport report, CancellationToken ct);
    Uri GetImageUri(ImageRef image, int maxWidth);
}
