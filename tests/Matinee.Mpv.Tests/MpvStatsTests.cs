using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Settings;
using Matinee.Mpv.Tests.Support;

namespace Matinee.Mpv.Tests;

/// <summary>The playback info overlay's numbers, and the subtitle style reaching mpv.</summary>
public sealed class MpvStatsTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private readonly LocalMediaServer _server = new();

    public void Dispose() => _server.Dispose();

    private PlayerMedia Media() => new(
        _server.Url("/Videos/v1/stream?static=true"),
        new Dictionary<string, string>(),
        [new AudioTrack(0, "und", null, true)],
        [],
        new TrackSelection(0, null),
        TimeSpan.Zero);

    [Fact]
    public async Task StatsBeforeAnyFileAreEmptyNotAnError()
    {
        await using var player = MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(true, 1.0, 64, NullAudio: true), a => a());

        var stats = player.ReadStats();

        Assert.Null(stats.VideoCodec);
        Assert.Null(stats.Width);
    }

    [Fact]
    public async Task StatsDescribeThePlayingVideo()
    {
        _server.Add("/Videos/v1/stream", TestVideo.Bytes ?? throw new InvalidOperationException(TestVideo.LastError), "video/x-matroska");
        await using var player = MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(false, 1.0, 64, NullAudio: true), a => a());
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);

        // The test video has no container frame rate, so Fps is mpv's estimate, which needs a second decoded frame:
        // it lags video-params by a few ms (more on a slow runner). Wait for both.
        await Wait.Until(() => player.ReadStats() is { Width: not null, Fps: not null }, "video-params and fps");
        var stats = player.ReadStats();

        Assert.Equal("h264", stats.VideoCodec);
        Assert.Equal((320, 180), (stats.Width, stats.Height));
        Assert.Equal("mkv", stats.Container);
        Assert.InRange(stats.Fps ?? 0, 24.9, 25.1);
        Assert.True(stats.HardwareDecoder is null or "no" or "", $"hwdec-current was {stats.HardwareDecoder}");
        Assert.NotNull(stats.DroppedFrames);
    }

    [Fact]
    public async Task StatsDescribeTheAudio()
    {
        _server.Add("/Videos/v1/stream", TestMedia.Wav(6), "audio/wav");
        await using var player = MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(true, 1.0, 64, NullAudio: true), a => a());
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);

        await Wait.Until(() => player.ReadStats().AudioChannels is not null, "audio-params");
        var stats = player.ReadStats();

        Assert.StartsWith("pcm", stats.AudioCodec);
        Assert.True(stats.AudioChannels >= 1);
    }

    [Fact]
    public async Task SubtitleStyleReachesMpv()
    {
        var style = SubtitleStyle.Default with { Position = 80, BackgroundBox = true, TextColor = "#FFFF00", OverrideEmbedded = true };
        await using var player = MpvPlayer.Create(new NullVideoSurface(),
            new PlayerOptions(true, 1.5, 64, NullAudio: true, SubtitleStyle: style), a => a());

        Assert.Equal("80.000000", player.Handle.GetString("sub-pos"));
        Assert.Equal("background-box", player.Handle.GetString("sub-border-style"));
        Assert.Equal("#FFFFFF00", player.Handle.GetString("sub-color"));
        Assert.Equal("force", player.Handle.GetString("sub-ass-override"));
        Assert.Equal("1.500000", player.Handle.GetString("sub-scale"));
    }
}
