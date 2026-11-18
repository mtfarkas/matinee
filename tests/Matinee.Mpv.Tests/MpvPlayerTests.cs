using System.Diagnostics;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Mpv.Tests.Support;

namespace Matinee.Mpv.Tests;

public sealed class MpvPlayerTests : IDisposable
{
    private const string Token = "tok";
    private const string Header = "MediaBrowser Client=\"Matinee\", Device=\"d\", DeviceId=\"i\", Version=\"0.3.0\", Token=\"tok\"";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly LocalMediaServer _server = new();

    public MpvPlayerTests()
    {
        _server.Add("/Videos/v1/stream", TestMedia.Wav(6), "audio/wav");
        _server.Add("/Videos/v1/s.srt", TestMedia.Srt(), "application/x-subrip");
    }

    public void Dispose() => _server.Dispose();

    private static MpvPlayer CreatePlayer() =>
        MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(true, 1.0, 64, NullAudio: true), a => a());

    private PlayerMedia Media(TimeSpan start = default, bool withSubtitle = false, Uri? stream = null)
    {
        var subs = withSubtitle
            ? new[] { new SubtitleTrack(1, "eng", "English", false, false, true, _server.Url("/Videos/v1/s.srt")) }
            : [];
        return new PlayerMedia(
            stream ?? _server.Url("/Videos/v1/stream?static=true&mediaSourceId=m1"),
            new Dictionary<string, string> { ["Authorization"] = Header },
            [new AudioTrack(0, "und", null, true)],
            subs,
            new TrackSelection(0, null),
            start);
    }

    private static async Task Eventually(Func<bool> condition, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > Timeout) Assert.Fail($"Timed out waiting for {what}");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task LoadStartsAtRequestedPositionAndKnowsDuration()
    {
        await using var player = CreatePlayer();
        await player.LoadAsync(Media(TimeSpan.FromSeconds(2)), CancellationToken.None).WaitAsync(Timeout);

        await Eventually(() => player.State.Position >= TimeSpan.FromSeconds(2), "position >= 2 s");
        await Eventually(() => player.State.Duration is not null, "duration");
        Assert.InRange(player.State.Duration!.Value.TotalSeconds, 5.8, 6.2);
        Assert.False(player.State.IsPaused);
    }

    [Fact]
    public async Task StreamRequestCarriesHeaderIntactAndNoTokenInUrl()
    {
        await using var player = CreatePlayer();
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);

        var requests = _server.Requests.ToList();
        Assert.NotEmpty(requests);
        Assert.All(requests, r =>
        {
            Assert.Equal(Header, r.Headers["Authorization"]);
            Assert.DoesNotContain(Token, r.Path);
            Assert.DoesNotContain("api_key", r.Path, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ApiKey", r.Path, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task ExternalSubtitleLoadsWithHeaderAndCanBeSelected()
    {
        await using var player = CreatePlayer();
        await player.LoadAsync(Media(withSubtitle: true), CancellationToken.None).WaitAsync(Timeout);

        var subRequest = Assert.Single(_server.Requests, r => r.Path.StartsWith("/Videos/v1/s.srt", StringComparison.Ordinal));
        Assert.Equal(Header, subRequest.Headers["Authorization"]);

        player.SelectSubtitle(1);
        await Eventually(() => player.Handle.GetInt64("sid") == 1, "sid = 1");
        player.SelectSubtitle(null);
        await Eventually(() => player.Handle.GetString("sid") == "no", "sid = no");
    }

    [Fact]
    public async Task PauseAndSeekUpdateState()
    {
        await using var player = CreatePlayer();
        var paused = new TaskCompletionSource();
        player.StateChanged += s =>
        {
            if (s.IsPaused) paused.TrySetResult();
        };
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);

        player.SetPaused(true);
        await paused.Task.WaitAsync(Timeout);
        player.Seek(TimeSpan.FromSeconds(4));
        await Eventually(() => Math.Abs(player.State.Position.TotalSeconds - 4) < 0.2, "position near 4 s");
    }

    [Fact]
    public async Task EndOfFileRaisesEndedOnce()
    {
        await using var player = CreatePlayer();
        var ended = 0;
        player.Ended += () => Interlocked.Increment(ref ended);
        await player.LoadAsync(Media(TimeSpan.FromSeconds(5)), CancellationToken.None).WaitAsync(Timeout);

        await Eventually(() => Volatile.Read(ref ended) > 0, "Ended");
        await Task.Delay(300);
        Assert.Equal(1, Volatile.Read(ref ended));
    }

    [Fact]
    public async Task UnreachableStreamFailsWithoutToken()
    {
        await using var player = CreatePlayer();
        var closedPort = new Uri("http://127.0.0.1:9/Videos/v1/stream?static=true");

        var error = await Assert.ThrowsAsync<PlayerException>(() => player.LoadAsync(Media(stream: closedPort), CancellationToken.None).WaitAsync(Timeout));
        Assert.DoesNotContain(Token, error.Message);
    }

    [Fact]
    public async Task IgnoresUserConfigAndWritesNoLog()
    {
        await using var player = CreatePlayer();
        Assert.Equal("no", player.Handle.GetString("options/config"));
        Assert.True(string.IsNullOrEmpty(player.Handle.GetString("options/log-file")));
    }

    [Fact]
    public async Task DisposeIsIdempotentAndQuick()
    {
        var player = CreatePlayer();
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);
        var sw = Stopwatch.StartNew();
        await player.DisposeAsync();
        await player.DisposeAsync();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"took {sw.Elapsed}");
    }
}
