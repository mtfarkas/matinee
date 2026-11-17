using System.Text.Json.Serialization.Metadata;
using Matinee.Core;
using Matinee.Jellyfin.Dto;
using Matinee.Jellyfin.Mapping;

namespace Matinee.Jellyfin;

/// <summary><see cref="IMediaServer"/> over the Jellyfin 10.10+ REST API. Every request carries the token header.</summary>
public sealed class JellyfinServer(HttpClient http, JellyfinSession session, JellyfinClientInfo client) : IMediaServer
{
    private string UserId => Uri.EscapeDataString(session.UserId);

    public async Task<IReadOnlyList<MediaLibrary>> GetLibrariesAsync(CancellationToken ct)
    {
        var result = await GetAsync($"UserViews?userId={UserId}", JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return (result.Items ?? []).Select(ItemMapper.ToLibrary).OfType<MediaLibrary>().ToList();
    }

    public async Task<IReadOnlyList<MediaItem>> GetNextUpAsync(int limit, CancellationToken ct)
    {
        var result = await GetAsync($"Shows/NextUp?userId={UserId}&limit={limit}&fields=UserData",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(result.Items);
    }

    public async Task<IReadOnlyList<MediaItem>> GetResumeAsync(int limit, CancellationToken ct)
    {
        var result = await GetAsync($"UserItems/Resume?userId={UserId}&limit={limit}&mediaTypes=Video",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(result.Items);
    }

    public async Task<IReadOnlyList<MediaItem>> GetLatestAsync(string libraryId, int limit, CancellationToken ct)
    {
        var items = await GetAsync($"Items/Latest?userId={UserId}&parentId={Esc(libraryId)}&limit={limit}",
            JellyfinJsonContext.Default.ListItemDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(items);
    }

    public async Task<PagedResult<MediaItem>> GetLibraryItemsAsync(string libraryId, int startIndex, int limit, CancellationToken ct)
    {
        var result = await GetAsync(
            $"Items?userId={UserId}&parentId={Esc(libraryId)}&recursive=true&includeItemTypes=Movie,Series" +
            $"&sortBy=SortName&startIndex={startIndex}&limit={limit}",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return new PagedResult<MediaItem>(ItemMapper.ToItems(result.Items), result.TotalRecordCount);
    }

    public async Task<IReadOnlyList<MediaItem>> GetEpisodesAsync(string seriesId, CancellationToken ct)
    {
        var result = await GetAsync($"Shows/{Esc(seriesId)}/Episodes?userId={UserId}&fields=UserData",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(result.Items);
    }

    /// <summary>Images need no token, so the URI is safe to hand to an image loader or cache.</summary>
    public Uri GetImageUri(string itemId, ImageKind kind, int maxWidth) =>
        new(session.ServerUri, $"Items/{Esc(itemId)}/Images/{kind}?maxWidth={maxWidth}&quality=90");

    public Task<PlaybackSource> GetPlaybackSourceAsync(string itemId, CancellationToken ct) => throw new NotImplementedException();

    public Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string itemId, CancellationToken ct) => throw new NotImplementedException();

    public Task ReportPlaybackStartAsync(PlaybackReport report, CancellationToken ct) => throw new NotImplementedException();

    public Task ReportPlaybackProgressAsync(PlaybackReport report, CancellationToken ct) => throw new NotImplementedException();

    public Task ReportPlaybackStoppedAsync(PlaybackReport report, CancellationToken ct) => throw new NotImplementedException();

    private async Task<T> GetAsync<T>(string relative, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var request = JellyfinHttp.Request(HttpMethod.Get, session.ServerUri, relative, client, session.AccessToken);
        return await JellyfinHttp.SendAsync(http, request, type, ct).ConfigureAwait(false);
    }

    private static string Esc(string value) => Uri.EscapeDataString(value);
}
