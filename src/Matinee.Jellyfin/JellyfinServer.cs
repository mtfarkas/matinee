using System.Net;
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

    public async Task<IReadOnlyList<MediaItem>> GetNextUpAsync(int limit, CancellationToken ct) =>
        await GetItemsAsync($"Shows/NextUp?userId={UserId}&limit={limit}&fields=UserData", ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MediaItem>> GetResumeAsync(int limit, CancellationToken ct) =>
        await GetItemsAsync($"UserItems/Resume?userId={UserId}&limit={limit}&mediaTypes=Video", ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MediaItem>> GetLatestAsync(string libraryId, int limit, CancellationToken ct)
    {
        var items = await GetAsync($"Items/Latest?userId={UserId}&parentId={Esc(libraryId)}&limit={limit}{ImageParams}",
            JellyfinJsonContext.Default.ListItemDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(items);
    }

    public async Task<PagedResult<MediaItem>> GetLibraryItemsAsync(string libraryId, int startIndex, int limit, CancellationToken ct)
    {
        var result = await GetAsync(
            $"Items?userId={UserId}&parentId={Esc(libraryId)}&recursive=true&includeItemTypes=Movie,Series,Video" + // Video: home-video ("Other") libraries
            $"&sortBy=SortName&startIndex={startIndex}&limit={limit}{ImageParams}",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return new PagedResult<MediaItem>(ItemMapper.ToItems(result.Items), result.TotalRecordCount);
    }

    public async Task<IReadOnlyList<MediaItem>> GetEpisodesAsync(string seriesId, CancellationToken ct) =>
        await GetItemsAsync($"Shows/{Esc(seriesId)}/Episodes?userId={UserId}&fields=UserData&isMissing=false", ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MediaItem>> GetSeasonsAsync(string seriesId, CancellationToken ct) =>
        await GetItemsAsync($"Shows/{Esc(seriesId)}/Seasons?userId={UserId}&fields=UserData", ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MediaItem>> SearchAsync(string query, int limit, CancellationToken ct) =>
        await GetItemsAsync(
            $"Items?userId={UserId}&searchTerm={Esc(query)}&includeItemTypes=Movie,Series,Episode&recursive=true&limit={limit}", ct)
            .ConfigureAwait(false);

    public async Task<MediaItemDetails> GetItemDetailsAsync(string itemId, CancellationToken ct) =>
        ItemMapper.ToDetails(await GetFullItemAsync(itemId, ct).ConfigureAwait(false), session.ServerUri, AuthorizationHeader);

    /// <summary>Images need no token, so the URI is safe to hand to an image loader or cache. The tag makes
    /// the URL change whenever the image does.</summary>
    public Uri GetImageUri(ImageRef image, int maxWidth)
    {
        var path = image.Kind == ImageKind.Backdrop ? "Backdrop/0" : image.Kind.ToString();
        return new Uri(session.ServerUri,
            $"Items/{Esc(image.ItemId)}/Images/{path}?tag={Esc(image.Tag)}&maxWidth={maxWidth}&quality=90");
    }

    /// <summary>Always the original file via the static stream URL: never a transcode.</summary>
    public async Task<PlaybackSource> GetPlaybackSourceAsync(string itemId, CancellationToken ct) =>
        ItemMapper.ToPlaybackSource(await GetFullItemAsync(itemId, ct).ConfigureAwait(false), session.ServerUri, AuthorizationHeader);

    private Task<ItemDto> GetFullItemAsync(string itemId, CancellationToken ct) =>
        GetAsync($"Items/{Esc(itemId)}?userId={UserId}&fields=MediaSources,MediaStreams,Chapters,Overview,Genres",
            JellyfinJsonContext.Default.ItemDto, ct);

    private string AuthorizationHeader => JellyfinHttp.AuthorizationHeader(client, session.AccessToken);

    /// <summary>List endpoints ask for one tag per image type, which is what the image refs are built from.</summary>
    private const string ImageParams = "&enableImageTypes=Primary,Backdrop,Thumb&imageTypeLimit=1";

    private async Task<IReadOnlyList<MediaItem>> GetItemsAsync(string relative, CancellationToken ct)
    {
        var result = await GetAsync(relative + ImageParams, JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(result.Items);
    }

    /// <summary>Intro/outro media segments (Jellyfin 10.10+). Servers without segment support (404) give none.</summary>
    public async Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string itemId, CancellationToken ct)
    {
        try
        {
            var result = await GetAsync($"MediaSegments/{Esc(itemId)}", JellyfinJsonContext.Default.MediaSegmentsResultDto, ct)
                .ConfigureAwait(false);
            return (result.Items ?? []).Select(ItemMapper.ToSegment).OfType<SkipSegment>().ToList();
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }
    }

    public Task ReportPlaybackStartAsync(PlaybackReport report, CancellationToken ct) => ReportAsync("Sessions/Playing", report, ct);

    public Task ReportPlaybackProgressAsync(PlaybackReport report, CancellationToken ct) => ReportAsync("Sessions/Playing/Progress", report, ct);

    public Task ReportPlaybackStoppedAsync(PlaybackReport report, CancellationToken ct) => ReportAsync("Sessions/Playing/Stopped", report, ct);

    private async Task ReportAsync(string relative, PlaybackReport report, CancellationToken ct)
    {
        var body = JellyfinHttp.Json(ItemMapper.ToReportDto(report), JellyfinJsonContext.Default.PlaybackReportDto);
        using var request = JellyfinHttp.Request(HttpMethod.Post, session.ServerUri, relative, client, session.AccessToken, body);
        await JellyfinHttp.SendAsync(http, request, ct).ConfigureAwait(false);
    }

    private async Task<T> GetAsync<T>(string relative, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var request = JellyfinHttp.Request(HttpMethod.Get, session.ServerUri, relative, client, session.AccessToken);
        return await JellyfinHttp.SendAsync(http, request, type, ct).ConfigureAwait(false);
    }

    private static string Esc(string value) => Uri.EscapeDataString(value);
}
