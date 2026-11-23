using System.Net;
using System.Text.Json;
using Matinee.Core;
using static Matinee.Jellyfin.Tests.JellyfinServerBrowsingTests;

namespace Matinee.Jellyfin.Tests;

public class JellyfinServerPlaybackTests
{
    private static async Task<(PlaybackSource, StubHttpHandler)> LoadSource()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("item-full.json"));
        return ((await server.GetPlaybackSourcesAsync("ep-205", CancellationToken.None))[0], stub);
    }

    private static readonly PlaybackReport Report = new("ep-205", "ms-205", TimeSpan.FromSeconds(90), true, 1, null);

    [Fact]
    public async Task StreamUriIsStaticDirectPlayWithoutToken()
    {
        var (source, stub) = await LoadSource();

        Assert.Equal("/jellyfin/Items/ep-205", stub.Requests[0].Path);
        Assert.Equal("?userId=user-1&fields=MediaSources,MediaStreams,Chapters,Overview,Genres,Trickplay", stub.Requests[0].Query);
        Assert.Equal("https://x/jellyfin/Videos/ep-205/stream?static=true&mediaSourceId=ms-205", source.StreamUri.ToString());
        Assert.DoesNotContain("tok-abc", source.StreamUri.ToString());
        Assert.DoesNotContain("api_key", source.StreamUri.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ApiKey", source.StreamUri.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(TokenHeader, source.RequestHeaders["Authorization"]);
        Assert.Equal(("ep-205", "ms-205", 10_000_000L), (source.ItemId, source.MediaSourceId, source.Bitrate));
    }

    [Fact]
    public async Task TracksAreMappedAndNormalized()
    {
        var (source, _) = await LoadSource();

        Assert.Equal(
            [
                new AudioTrack(1, "eng", "English - Dolby Digital+ - 5.1 - Default", true),
                new AudioTrack(2, "ger", "Deutsch Stereo", false),
            ],
            source.AudioTracks);
        Assert.Equal([3, 4, 5, 6], source.SubtitleTracks.Select(s => s.Index));
        Assert.Equal([false, true, false, false], source.SubtitleTracks.Select(s => s.IsForced));
        Assert.Equal(["eng", "eng", "hun", "und"], source.SubtitleTracks.Select(s => s.Language));
        Assert.Null(source.SubtitleTracks[0].ExternalUri);
        Assert.True(source.SubtitleTracks[2].IsExternal);
        Assert.Equal("https://x/jellyfin/Videos/ep-205/ms-205/Subtitles/5/0/Stream.srt", source.SubtitleTracks[2].ExternalUri?.ToString());
    }

    [Fact]
    public async Task SubtitleStreamTitleIsKeptForTrackMemory()
    {
        var (source, _) = await LoadSource();

        Assert.Equal("Full Subs [Group]", source.SubtitleTracks[0].StreamTitle);
        Assert.Equal("Full Subs [Group] - English - SUBRIP", source.SubtitleTracks[0].Title);
        Assert.Null(source.SubtitleTracks[1].StreamTitle);
    }

    [Fact]
    public async Task ExternalSubtitleWithoutDeliveryUrlIsBuiltFromIds()
    {
        var (source, _) = await LoadSource();

        Assert.Equal("https://x/jellyfin/Videos/ep-205/ms-205/Subtitles/6/0/Stream.ass", source.SubtitleTracks[3].ExternalUri?.ToString());
    }

    [Fact]
    public async Task ChaptersAndDurationMapped()
    {
        var (source, _) = await LoadSource();

        Assert.Equal(TimeSpan.FromMinutes(22), source.Duration);
        Assert.Equal(
            [
                new Chapter("Cold open", TimeSpan.Zero),
                new Chapter("Opening", TimeSpan.FromSeconds(90)),
                new Chapter("Part A", TimeSpan.FromSeconds(180)),
                new Chapter(null, TimeSpan.FromMinutes(21)),
            ],
            source.Chapters);
    }

    [Fact]
    public async Task ItemWithoutMediaSourcesThrows()
    {
        var (server, stub) = Create();
        stub.EnqueueOk("""{"Id":"x","Name":"x","Type":"Movie","MediaSources":[]}""");

        await Assert.ThrowsAsync<InvalidDataException>(() => server.GetPlaybackSourcesAsync("x", CancellationToken.None));
    }

    [Fact]
    public async Task SegmentsKeepIntroOutroOnly()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("segments.json"));

        var segments = await server.GetSegmentsAsync("ep-205", CancellationToken.None);

        Assert.Equal(
            [
                new SkipSegment(SegmentKind.Intro, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(180)),
                new SkipSegment(SegmentKind.Outro, TimeSpan.FromMinutes(21), TimeSpan.FromMinutes(22)),
            ],
            segments);
        Assert.Equal("/jellyfin/MediaSegments/ep-205", stub.Requests[0].Path);
        Assert.Equal(TokenHeader, stub.Requests[0].Authorization);
    }

    [Fact]
    public async Task SegmentsNotFoundGivesEmpty()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.NotFound);

        Assert.Empty(await server.GetSegmentsAsync("ep-205", CancellationToken.None));
    }

    [Fact]
    public async Task ProgressReportBodyUsesTicksAndDirectPlay()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.NoContent);

        await server.ReportPlaybackProgressAsync(Report, CancellationToken.None);

        var request = Assert.Single(stub.Requests);
        Assert.Equal((HttpMethod.Post, "/jellyfin/Sessions/Playing/Progress"), (request.Message.Method, request.Path));
        Assert.Equal(TokenHeader, request.Authorization);
        using var body = JsonDocument.Parse(request.Body!);
        var root = body.RootElement;
        Assert.Equal("ep-205", root.GetProperty("ItemId").GetString());
        Assert.Equal("ms-205", root.GetProperty("MediaSourceId").GetString());
        Assert.Equal(900_000_000L, root.GetProperty("PositionTicks").GetInt64());
        Assert.True(root.GetProperty("IsPaused").GetBoolean());
        Assert.Equal(1, root.GetProperty("AudioStreamIndex").GetInt32());
        Assert.Equal(-1, root.GetProperty("SubtitleStreamIndex").GetInt32());
        Assert.Equal("DirectPlay", root.GetProperty("PlayMethod").GetString());
        Assert.True(root.GetProperty("CanSeek").GetBoolean());
    }

    [Fact]
    public async Task StartAndStopHitCorrectPaths()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.NoContent).Enqueue(HttpStatusCode.NoContent);

        await server.ReportPlaybackStartAsync(Report, CancellationToken.None);
        await server.ReportPlaybackStoppedAsync(Report with { SubtitleIndex = 4 }, CancellationToken.None);

        Assert.Equal(["/jellyfin/Sessions/Playing", "/jellyfin/Sessions/Playing/Stopped"], stub.Requests.Select(r => r.Path));
        Assert.All(stub.Requests, r => Assert.Equal(HttpMethod.Post, r.Message.Method));
        using var stopped = JsonDocument.Parse(stub.Requests[1].Body!);
        Assert.Equal(4, stopped.RootElement.GetProperty("SubtitleStreamIndex").GetInt32());
    }

    [Fact]
    public async Task ExpiredTokenOnReportThrowsAuthExpired()
    {
        var (server, stub) = Create();
        stub.Enqueue(HttpStatusCode.Unauthorized);

        await Assert.ThrowsAsync<AuthExpiredException>(() => server.ReportPlaybackProgressAsync(Report, CancellationToken.None));
    }

    private const string TrickplayJson =
        """
        "Trickplay": {
          "other-source": { "320": { "Width": 320, "Height": 180, "TileWidth": 5, "TileHeight": 5, "ThumbnailCount": 9, "Interval": 1000 } },
          "ms-205": {
            "160": { "Width": 160, "Height": 90, "TileWidth": 10, "TileHeight": 10, "ThumbnailCount": 132, "Interval": 10000, "Bandwidth": 1 },
            "320": { "Width": 320, "Height": 180, "TileWidth": 10, "TileHeight": 10, "ThumbnailCount": 132, "Interval": 10000, "Bandwidth": 1 }
          }
        },
        """;

    [Fact]
    public async Task ManifestMapsClosestWidth()
    {
        var (server, stub) = Create();
        var json = Fixture("item-full.json");
        stub.EnqueueOk("{" + TrickplayJson + json[(json.IndexOf('{') + 1)..]);

        var source = (await server.GetPlaybackSourcesAsync("ep-205", CancellationToken.None))[0];

        Assert.Equal(new Core.Trickplay.TrickplayManifest(320, 180, 10, 10, 132, TimeSpan.FromSeconds(10)), source.Trickplay);
    }

    [Fact]
    public async Task NoTrickplayMapsNull()
    {
        var (source, _) = await LoadSource();

        Assert.Null(source.Trickplay);
    }

    [Fact]
    public async Task TileRequestCarriesTokenAndSource()
    {
        var (server, stub) = Create();
        stub.EnqueueOk("JPEGDATA");

        var bytes = await server.GetTrickplayTileAsync("ep 205", "ms-205", 320, 3, CancellationToken.None);

        Assert.Equal("JPEGDATA"u8.ToArray(), bytes);
        Assert.Equal("/jellyfin/Videos/ep%20205/Trickplay/320/3.jpg", stub.Requests[0].Path);
        Assert.Equal("?mediaSourceId=ms-205", stub.Requests[0].Query);
        Assert.Equal(TokenHeader, stub.Requests[0].Authorization);
    }
}
