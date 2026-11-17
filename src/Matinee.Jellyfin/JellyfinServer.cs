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
            $"Items?userId={UserId}&parentId={Esc(libraryId)}&recursive=true&includeItemTypes=Movie,Series,Video" + // Video: home-video ("Other") libraries

            $"&sortBy=SortName&startIndex={startIndex}&limit={limit}",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return new PagedResult<MediaItem>(ItemMapper.ToItems(result.Items), result.TotalRecordCount);
    }

    public async Task<IReadOnlyList<MediaItem>> GetEpisodesAsync(string seriesId, CancellationToken ct)
    {
        var result = await GetAsync($"Shows/{Esc(seriesId)}/Episodes?userId={UserId}&fields=UserData&isMissing=false",
            JellyfinJsonContext.Default.ItemsResultDto, ct).ConfigureAwait(false);
        return ItemMapper.ToItems(result.Items);
    }

    /// <summary>Images need no token, so the URI is safe to hand to an image loader or cache.</summary>
    public Uri GetImageUri(string itemId, ImageKind kind, int maxWidth) =>
        new(session.ServerUri, $"Items/{Esc(itemId)}/Images/{kind}?maxWidth={maxWidth}&quality=90");

    /// <summary>Always the original file via the static stream URL: never a transcode.</summary>
    public async Task<PlaybackSource> GetPlaybackSourceAsync(string itemId, CancellationToken ct)
    {
        var item = await GetAsync($"Users/{UserId}/Items/{Esc(itemId)}?fields=MediaSources,MediaStreams,Chapters",
            JellyfinJsonContext.Default.ItemFullDto, ct).ConfigureAwait(false);
        return ItemMapper.ToPlaybackSource(item, session.ServerUri, JellyfinHttp.AuthorizationHeader(client, session.AccessToken));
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
