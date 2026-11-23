using Matinee.Core;
using static Matinee.Jellyfin.Tests.JellyfinServerBrowsingTests;

namespace Matinee.Jellyfin.Tests;

/// <summary>Items with several media sources: every one is mapped, each with its own streams, URL and trickplay.</summary>
public class JellyfinServerVersionsTests
{
    private static async Task<IReadOnlyList<PlaybackSource>> LoadSources()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("item-versions.json"));
        return await server.GetPlaybackSourcesAsync("movie-9", CancellationToken.None);
    }

    [Fact]
    public async Task EverySourceIsMappedInServerOrder()
    {
        var sources = await LoadSources();

        Assert.Equal(["ms-4k", "ms-1080"], sources.Select(s => s.MediaSourceId));
        Assert.Equal("https://x/jellyfin/Videos/movie-9/stream?static=true&mediaSourceId=ms-1080", sources[1].StreamUri.ToString());
        Assert.Equal([71_000_000L, 11_000_000L], sources.Select(s => s.Bitrate ?? 0));
        Assert.All(sources, s => Assert.Equal("movie-9", s.ItemId));
    }

    [Fact]
    public async Task EachSourceHasItsOwnTracks()
    {
        var sources = await LoadSources();

        Assert.Equal(["eng"], sources[0].AudioTracks.Select(a => a.Language));
        Assert.Equal(["ger", "eng"], sources[1].AudioTracks.Select(a => a.Language));
        Assert.Equal("https://x/jellyfin/Videos/movie-9/ms-1080/Subtitles/3/0/Stream.srt", sources[1].SubtitleTracks[0].ExternalUri?.ToString());
    }

    [Fact]
    public async Task TrickplayIsPerSource()
    {
        var sources = await LoadSources();

        Assert.Null(sources[0].Trickplay);
        Assert.Equal(134, sources[1].Trickplay?.Height);
    }

    [Fact]
    public async Task VersionDescribesTheFile()
    {
        var sources = await LoadSources();

        Assert.Equal(new MediaVersion("Arrival - 2160p Remux", 3840, 2160, "hevc", "DOVIWithHDR10", 62_500_000_000, "mkv"), sources[0].Version);
        Assert.Equal(new MediaVersion("Arrival - 1080p", 1920, 800, "h264", "SDR", 9_800_000_000, "mp4"), sources[1].Version);
    }

    [Fact]
    public async Task RangeFallsBackToVideoRangeWithoutAType()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("item-full.json"));

        var source = (await server.GetPlaybackSourcesAsync("ep-205", CancellationToken.None))[0];

        Assert.Equal(new MediaVersion("S02E05", null, null, "hevc", "HDR", 1_650_000_000, "mkv"), source.Version);
    }

    [Fact]
    public async Task DetailsListEveryVersionWithTheFirstAsDefault()
    {
        var (server, stub) = Create();
        stub.EnqueueOk(Fixture("item-versions.json"));

        var details = await server.GetItemDetailsAsync("movie-9", CancellationToken.None);

        Assert.Equal("ms-4k", details.Source?.MediaSourceId);
        Assert.Equal(["ms-4k", "ms-1080"], details.Playable.Select(s => s.MediaSourceId));
    }
}
