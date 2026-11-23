using Matinee.Core.Playback;

namespace Matinee.Core.Tests;

public sealed class MediaVersionsTests
{
    private static PlaybackSource Source(string id, MediaVersion? version) => new(
        "item", id, new Uri($"http://fake/Videos/item/stream?static=true&mediaSourceId={id}"),
        new Dictionary<string, string>(), null, TimeSpan.FromMinutes(22), [], [], [], Version: version);

    private static MediaVersion V(string? name, int? height, string? range = "SDR") =>
        new(name, height is { } h ? h * 16 / 9 : null, height, "hevc", range, null, "mkv");

    [Fact]
    public void NoHintTakesTheFirst()
    {
        var sources = new[] { Source("a", V(null, 2160)), Source("b", V(null, 1080)) };

        Assert.Equal("a", MediaVersions.Closest(sources, null).MediaSourceId);
    }

    [Fact]
    public void SameServerNameWins()
    {
        var sources = new[] { Source("a", V("4K Remux", 2160)), Source("b", V("1080p", 1080)) };

        Assert.Equal("b", MediaVersions.Closest(sources, Source("x", V("1080P", 2160))).MediaSourceId);
    }

    [Fact]
    public void ThenSameHeightAndRange()
    {
        var sources = new[] { Source("a", V(null, 2160, "HDR10")), Source("b", V(null, 2160, "SDR")), Source("c", V(null, 1080)) };

        Assert.Equal("b", MediaVersions.Closest(sources, Source("x", V("Other", 2160, "SDR"))).MediaSourceId);
    }

    [Fact]
    public void ThenTheTallestNotTallerThanTheHint()
    {
        var sources = new[] { Source("a", V(null, 2160)), Source("b", V(null, 480)), Source("c", V(null, 720)) };

        Assert.Equal("c", MediaVersions.Closest(sources, Source("x", V(null, 1080))).MediaSourceId);
    }

    [Fact]
    public void ElseTheFirst()
    {
        var sources = new[] { Source("a", V(null, 2160)), Source("b", null) };

        Assert.Equal("a", MediaVersions.Closest(sources, Source("x", V(null, 720))).MediaSourceId);
        Assert.Equal("a", MediaVersions.Closest(sources, Source("x", null)).MediaSourceId);
    }

    [Fact]
    public void EmptyThrows() =>
        Assert.Throws<ArgumentException>(() => MediaVersions.Closest([], null));

    [Fact]
    public void DetailsWithoutVersionsListTheSourceAlone()
    {
        var item = new MediaItem("item", "Film", MediaItemKind.Movie, null, null, null, null, null, null, false);
        var source = Source("a", null);

        Assert.Equal([source], new MediaItemDetails(item, null, null, [], null, source).Playable);
        Assert.Empty(new MediaItemDetails(item, null, null, [], null, null).Playable);
    }
}
