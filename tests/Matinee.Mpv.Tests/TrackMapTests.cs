using Matinee.Core;

namespace Matinee.Mpv.Tests;

public class TrackMapTests
{
    private static AudioTrack Audio(int index, string language = "eng") => new(index, language, null, false);

    private static SubtitleTrack Sub(int index, string language = "eng", Uri? external = null) =>
        new(index, language, null, false, false, external is not null, external);

    private static MpvTrack Mpv(long id, string type, bool external = false, string? file = null) =>
        new(id, type, external, file, null);

    [Fact]
    public void EmbeddedTracksMapByOrderWithinType()
    {
        var audio = new[] { Audio(1), Audio(2, "jpn") };
        var tracks = new[] { Mpv(1, "video"), Mpv(1, "audio"), Mpv(2, "audio") };

        Assert.Equal(2, TrackMap.ToMpvAudio(2, audio, tracks));
        Assert.Equal(1, TrackMap.ToMpvAudio(1, audio, tracks));
    }

    [Fact]
    public void ExternalSubtitlesListedFirstStillMapToTheirFiles()
    {
        var external = new Uri("http://x/s.srt");
        var subs = new[] { Sub(0, "hun", external), Sub(3) };
        var tracks = new[]
        {
            Mpv(1, "audio"), Mpv(2, "audio"),
            Mpv(1, "sub"),
            Mpv(2, "sub", external: true, file: "http://x/s.srt"),
        };

        Assert.Equal(2, TrackMap.ToMpvSubtitle(0, subs, tracks));
        Assert.Equal(1, TrackMap.ToMpvSubtitle(3, subs, tracks));
    }

    [Fact]
    public void UnknownServerIndexMapsToNull()
    {
        var subs = new[] { Sub(3) };
        var tracks = new[] { Mpv(1, "sub") };

        Assert.Null(TrackMap.ToMpvSubtitle(9, subs, tracks));
        Assert.Null(TrackMap.ToMpvAudio(9, [Audio(1)], [Mpv(1, "audio")]));
    }

    [Fact]
    public void EmbeddedTrackBeyondMpvTracksMapsToNull()
    {
        // The server lists two embedded subtitles, mpv found only one.
        var subs = new[] { Sub(3), Sub(4) };
        Assert.Null(TrackMap.ToMpvSubtitle(4, subs, [Mpv(1, "sub")]));
    }

    [Fact]
    public void UntaggedTracksStillMapByOrder()
    {
        var audio = new[] { Audio(1, "und"), Audio(2, "und") };
        Assert.Equal(2, TrackMap.ToMpvAudio(2, audio, [Mpv(1, "audio"), Mpv(2, "audio")]));
    }

    [Fact]
    public void ExternalSubtitleMapsByEscapedUrl()
    {
        // mpv's external-filename is the escaped URL it was given.
        var subs = new[] { Sub(0, "eng", new Uri("http://x/a%20b.srt")) };
        var tracks = new[] { Mpv(1, "audio"), Mpv(2, "sub", external: true, file: "http://x/a%20b.srt") };

        Assert.Equal(2, TrackMap.ToMpvSubtitle(0, subs, tracks));
    }
}
