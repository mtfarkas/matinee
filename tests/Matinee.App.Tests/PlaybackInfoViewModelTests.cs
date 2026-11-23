using Avalonia.Input;
using Matinee.App.Features.Player;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Settings;
using Matinee.Core.Tracks;
using Matinee.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class PlaybackInfoViewModelTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private int _reads;

    private PlaybackInfoViewModel Info() => new(_time, a => a())
    {
        Read = () =>
        {
            _reads++;
            return [new InfoLine("Reads", _reads.ToString(System.Globalization.CultureInfo.InvariantCulture))];
        },
    };

    [Fact]
    public void ClosedReadsNothing()
    {
        using var info = Info();
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(0, _reads);
        Assert.Empty(info.Lines);
    }

    [Fact]
    public void OpenReadsAtOnceThenEverySecond()
    {
        using var info = Info();
        info.Toggle();
        _time.Advance(TimeSpan.Zero);
        Assert.Equal("1", Assert.Single(info.Lines).Value);

        _time.Advance(TimeSpan.FromSeconds(1));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("3", Assert.Single(info.Lines).Value);
    }

    [Fact]
    public void ClosingStopsReading()
    {
        using var info = Info();
        info.Toggle();
        _time.Advance(TimeSpan.Zero);
        info.Toggle();
        var reads = _reads;

        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(reads, _reads);
        Assert.False(info.IsOpen);
    }

    [Fact]
    public void DisposedNeverReadsAgain()
    {
        var info = Info();
        info.Dispose();
        info.Toggle();

        _time.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(0, _reads);
    }

    // ---- In the player ----

    private PlayerViewModel Player(FakePlayer player, out FakeMediaServer server)
    {
        var item = new MediaItem("movie", "Film", MediaItemKind.Movie, null, null, null, null, TimeSpan.FromMinutes(90), null, false);
        var source = new PlaybackSource("movie", "ms", new Uri("http://fake/Videos/movie/stream"), new Dictionary<string, string>(),
            8_000_000, TimeSpan.FromMinutes(90), [new AudioTrack(1, "eng", null, true)], [], [],
            Version: new MediaVersion("Director's cut", 1920, 1080, "h264", "SDR", null, "mkv"));
        var fake = server = new FakeMediaServer { Sources = _ => source };
        var memory = new TrackMemoryStore(_dir.Path);
        var settings = new SettingsStore(_dir.Path);
        return new PlayerViewModel(new PlayRequest(item, source, new TrackSelection(1, null), TimeSpan.Zero),
            p => new PlaybackSession(p, fake, new PlaybackPlanner(fake, memory, () => AppSettings.Default.DefaultTracks),
                memory, settings.Load, _time, a => a()),
            settings, _time, a => a());
    }

    [Fact]
    public async Task IKeyTogglesTheOverlayWithThePlayersNumbers()
    {
        var player = new FakePlayer { Stats = new PlaybackStats { VideoCodec = "h264", Width = 1920, Height = 1080, HardwareDecoder = "d3d11va" } };
        var vm = Player(player, out _);
        await vm.StartAsync(player);

        Assert.True(vm.HandleKey(Key.I, KeyModifiers.None));
        _time.Advance(TimeSpan.Zero);

        Assert.True(vm.Info.IsOpen);
        var lines = vm.Info.Lines.ToDictionary(l => l.Label, l => l.Value);
        Assert.Equal("Hardware (d3d11va)", lines["Decoder"]);
        Assert.StartsWith("Director's cut", lines["Source"]);

        vm.ToggleInfoCommand.Execute(null);
        Assert.False(vm.Info.IsOpen);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task ClosingThePlayerStopsTheReads()
    {
        var player = new FakePlayer();
        var vm = Player(player, out _);
        await vm.StartAsync(player);
        vm.Info.Toggle();
        _time.Advance(TimeSpan.Zero);
        await vm.CloseAsync();
        var reads = player.StatsReads;

        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(reads, player.StatsReads);
    }
}
