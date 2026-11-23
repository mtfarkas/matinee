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
        _server.Add("/Videos/v1/my%20subs.srt", TestMedia.Srt(), "application/x-subrip");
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
    [Trait("Job", "Windows")] // smoke check of the shipped DLL: loads and plays
    public async Task LoadStartsAtRequestedPositionAndKnowsDuration()
    {
        await using var player = CreatePlayer();
        await player.LoadAsync(Media(TimeSpan.FromSeconds(2)), CancellationToken.None).WaitAsync(Timeout);

        await Eventually(() => player.State.Position >= TimeSpan.FromSeconds(2), "position >= 2 s");
        await Eventually(() => player.State.Duration is not null, "duration");
        Assert.InRange(player.State.Duration!.Value.TotalSeconds, 5.8, 6.2);
        // The load unpauses on file-loaded, but IsPaused follows mpv's "pause" property event, which can arrive after
        // LoadAsync returns (it raced on the Linux runner). Playing means the event arrives, not that it already has.
        await Eventually(() => !player.State.IsPaused, "unpaused");
    }

    [Fact]
    [Trait("Job", "Windows")] // smoke check of the shipped DLL: auth header over HTTP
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
    public async Task StreamThatDiesMidFileFailsInsteadOfEnding()
    {
        // A 60 s file whose connection always drops after ~1 s of audio (8 kHz, 16-bit mono = 16 000 bytes/s).
        _server.Add("/Videos/v2/stream", TestMedia.Wav(60), "audio/wav");
        _server.TruncateAfter("/Videos/v2/stream", 44 + 16_000);
        await using var player = CreatePlayer();
        var ended = 0;
        string? failure = null;
        player.Ended += () => Interlocked.Increment(ref ended);
        player.Failed += m => failure = m;

        // Older FFmpeg (Ubuntu 24.04's, used by the Linux CI job) retries the dropped connection for ~10 s before the load
        // completes; the shipped libmpv builds are newer. The outcome checked below is the same either way.
        await player.LoadAsync(Media(stream: _server.Url("/Videos/v2/stream?static=true")), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(30));

        await Eventually(() => failure is not null || Volatile.Read(ref ended) > 0, "Failed or Ended");
        Assert.Equal(0, Volatile.Read(ref ended));
        Assert.DoesNotContain(Token, failure);
    }

    [Fact]
    public async Task NewLoadResetsPositionAndDuration()
    {
        await using var player = CreatePlayer();
        await player.LoadAsync(Media(TimeSpan.FromSeconds(3)), CancellationToken.None).WaitAsync(Timeout);
        await Eventually(() => player.State.Duration is not null && player.State.Position >= TimeSpan.FromSeconds(3), "first file");

        var second = player.LoadAsync(Media(TimeSpan.FromSeconds(1)), CancellationToken.None);

        Assert.Null(player.State.Duration);
        Assert.Equal(TimeSpan.FromSeconds(1), player.State.Position);
        await second.WaitAsync(Timeout);
    }

    [Fact]
    public async Task LastOfQuickSeeksWhilePausedReachesSubscribers()
    {
        await using var player = CreatePlayer();
        PlayerState? last = null;
        player.StateChanged += s => last = s;
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);
        player.SetPaused(true);
        await Eventually(() => last is { IsPaused: true }, "paused");
        await Task.Delay(400);

        player.Seek(TimeSpan.FromSeconds(2));
        await Task.Delay(50);
        player.Seek(TimeSpan.FromSeconds(4));
        await Task.Delay(800);

        Assert.InRange(last!.Position.TotalSeconds, 3.8, 4.2);
    }

    [Fact]
    public async Task LoadAfterDisposeThrows()
    {
        var player = CreatePlayer();
        await player.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => player.LoadAsync(Media(), CancellationToken.None));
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

    [Fact]
    public async Task EndedFiresAgainAfterSeekingBackFromTheEnd()
    {
        await using var player = CreatePlayer();
        var ended = 0;
        player.Ended += () => Interlocked.Increment(ref ended);
        await player.LoadAsync(Media(TimeSpan.FromSeconds(5)), CancellationToken.None).WaitAsync(Timeout);
        await Eventually(() => Volatile.Read(ref ended) == 1, "first Ended");

        player.Seek(TimeSpan.FromSeconds(4.5));
        player.SetPaused(false);

        await Eventually(() => Volatile.Read(ref ended) == 2, "second Ended");
    }

    [Fact]
    public async Task SubtitleWithSpaceInItsPathLoadsAndMaps()
    {
        await using var player = CreatePlayer();
        var media = Media() with
        {
            Subtitles = [new SubtitleTrack(1, "eng", "English", false, false, true, _server.Url("/Videos/v1/my subs.srt"))],
        };

        await player.LoadAsync(media, CancellationToken.None).WaitAsync(Timeout);

        var subRequest = Assert.Single(_server.Requests, r => r.Path == "/Videos/v1/my%20subs.srt");
        Assert.Equal(Header, subRequest.Headers["Authorization"]);
        player.SelectSubtitle(1);
        await Eventually(() => player.Handle.GetInt64("sid") == 1, "sid = 1");
    }

    [Fact]
    public async Task DisposeWaitsForTheEventThreadBeforeDestroying()
    {
        var armed = false;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var gate = new ManualResetEventSlim();
        var player = MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(true, 1.0, 64, NullAudio: true), action =>
        {
            // Only the event thread is held (outside mpv_wait_event); a trailing post from the throttle's timer runs
            // inline, so no thread-pool timer thread ever blocks here.
            if (Volatile.Read(ref armed) && Thread.CurrentThread.Name == "mpv events")
            {
                entered.TrySetResult();
                gate.Wait();
            }
            action();
        }, joinTimeout: TimeSpan.FromMilliseconds(200));
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);
        Volatile.Write(ref armed, true);
        player.SetPaused(true);
        await entered.Task.WaitAsync(Timeout);

        var sw = Stopwatch.StartNew();
        await player.DisposeAsync().AsTask().WaitAsync(Timeout);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"took {sw.Elapsed}");
        Assert.False(player.Destroyed);

        Volatile.Write(ref armed, false);
        gate.Set();
        await Eventually(() => player.Destroyed, "destroyed after the event thread stopped");
    }

    [Fact]
    public async Task JoinTimeoutIsPerPlayer()
    {
        var shortened = MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(true, 1.0, 64, NullAudio: true), a => a(),
            joinTimeout: TimeSpan.FromMilliseconds(200));
        var regular = MpvPlayer.Create(new NullVideoSurface(), new PlayerOptions(true, 1.0, 64, NullAudio: true), a => a());

        await shortened.DisposeAsync().AsTask().WaitAsync(Timeout);
        await regular.DisposeAsync().AsTask().WaitAsync(Timeout);

        Assert.True(shortened.Destroyed);
        Assert.True(regular.Destroyed);
    }

    [Fact]
    public async Task LoadResetsDelays()
    {
        await using var player = CreatePlayer();
        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);
        player.SetSubtitleDelay(TimeSpan.FromMilliseconds(500));
        player.SetAudioDelay(TimeSpan.FromMilliseconds(-300));
        await Eventually(() => player.Handle.GetDouble("sub-delay") is 0.5, "sub-delay set");
        Assert.Equal(-0.3, player.Handle.GetDouble("audio-delay")!.Value, 3);

        await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);

        Assert.Equal(0, player.Handle.GetDouble("sub-delay"));
        Assert.Equal(0, player.Handle.GetDouble("audio-delay"));
    }
}
