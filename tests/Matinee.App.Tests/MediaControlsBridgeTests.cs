using Matinee.App.Features.Player;
using Matinee.App.Platform;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Settings;
using Matinee.Core.Tracks;
using Matinee.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class MediaControlsBridgeTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeMediaServer _server = new();
    private readonly FakePlayer _player = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsStore _settings;
    private readonly TrackMemoryStore _memory;
    private readonly FakeMediaControls _controls = new();
    private readonly Dictionary<ImageRef, TaskCompletionSource<byte[]?>> _artwork = [];

    private static readonly ImageRef Still1 = new("ep1", ImageKind.Primary, "s1");
    private static readonly ImageRef Still2 = new("ep2", ImageKind.Primary, "s2");
    private static readonly ImageRef ShowPoster = new("series-1", ImageKind.Primary, "p");
    private static readonly MediaItem E1 = Ep("ep1", 1, Still1);
    private static readonly MediaItem E2 = Ep("ep2", 2, Still2);

    public MediaControlsBridgeTests()
    {
        _settings = new SettingsStore(_dir.Path);
        _memory = new TrackMemoryStore(_dir.Path);
        _server.Sources = id => new PlaybackSource(id, "ms", new Uri($"http://fake/Videos/{id}/stream?static=true"),
            new Dictionary<string, string>(), null, TimeSpan.FromMinutes(24), [new AudioTrack(1, "jpn", null, true)], [], []);
        _server.Episodes = _ => [E1, E2];
    }

    public void Dispose() => _dir.Dispose();

    private static MediaItem Ep(string id, int episode, ImageRef? still) =>
        new(id, $"Episode {episode}", MediaItemKind.Episode, "series-1", "Show", 1, episode, TimeSpan.FromMinutes(24), null,
            false, Poster: ShowPoster, Landscape: still);

    private static MediaItem Movie() =>
        new("movie", "Film", MediaItemKind.Movie, null, null, null, null, TimeSpan.FromMinutes(90), null, false,
            Poster: new ImageRef("movie", ImageKind.Primary, "mp"));

    private Task<byte[]?> LoadArtwork(ImageRef image, CancellationToken ct)
    {
        if (!_artwork.TryGetValue(image, out var pending)) _artwork[image] = pending = new TaskCompletionSource<byte[]?>();
        return pending.Task;
    }

    private PlayerViewModel Vm(MediaItem item)
    {
        var request = new PlayRequest(item, _server.Sources!(item.Id), new TrackSelection(1, null), TimeSpan.Zero);
        var vm = new PlayerViewModel(request,
            p => new PlaybackSession(p, _server, new PlaybackPlanner(_server, _memory, () => AppSettings.Default.DefaultTracks),
                _memory, _settings.Load, _time, a => a()),
            _settings, _time, a => a());
        MediaControlsBridge.Attach(vm, _controls, LoadArtwork);
        return vm;
    }

    private async Task<PlayerViewModel> Started(MediaItem item)
    {
        var vm = Vm(item);
        await vm.StartAsync(_player);
        return vm;
    }

    [Fact]
    public void NothingShowsBeforeTheFirstFileLoads()
    {
        Vm(E1);
        Assert.Empty(_controls.Shown);
    }

    [Fact]
    public async Task AnEpisodeShowsItsNameUnderTheShowAndCode()
    {
        await Started(E1);

        var shown = _controls.Last!;
        Assert.Equal("Episode 1", shown.Title);
        Assert.Equal("Show · S1 E1", shown.Subtitle);
        Assert.False(shown.IsPaused);
        Assert.True(shown.HasNext);
        Assert.Null(shown.Artwork);
    }

    [Fact]
    public async Task AMovieShowsItsNameAlone()
    {
        await Started(Movie());

        var shown = _controls.Last!;
        Assert.Equal("Film", shown.Title);
        Assert.Null(shown.Subtitle);
        Assert.False(shown.HasNext);
    }

    [Fact]
    public async Task PauseFollowsThePlayer()
    {
        await Started(E1);

        _player.SetPaused(true);
        Assert.True(_controls.Last!.IsPaused);
        _player.SetPaused(false);
        Assert.False(_controls.Last!.IsPaused);
    }

    [Fact]
    public async Task TheEpisodeStillIsTheArtworkElseThePoster()
    {
        await Started(E1);
        Assert.Contains(Still1, _artwork.Keys);

        await Started(Movie());
        Assert.Contains(new ImageRef("movie", ImageKind.Primary, "mp"), _artwork.Keys);
    }

    [Fact]
    public async Task ArtworkShowsOnceLoaded()
    {
        await Started(E1);
        byte[] jpeg = [1, 2, 3];

        _artwork[Still1].SetResult(jpeg);

        Assert.Same(jpeg, _controls.Last!.Artwork);
        Assert.Equal("Episode 1", _controls.Last!.Title);
    }

    [Fact]
    public async Task ANextEpisodeShowsItsOwnTextAndArtwork()
    {
        var vm = await Started(E1);
        await vm.PlayNextEpisodeCommand.ExecuteAsync(null);

        Assert.Equal("Episode 2", _controls.Last!.Title);
        Assert.False(_controls.Last!.HasNext);

        _artwork[Still1].SetResult([1]); // the old episode's picture arrives late: ignored
        Assert.Null(_controls.Last!.Artwork);
        _artwork[Still2].SetResult([2]);
        Assert.Equal([2], _controls.Last!.Artwork!);
    }

    [Fact]
    public async Task ClosingClearsAndStopsFollowing()
    {
        var vm = await Started(E1);
        await vm.CloseAsync();

        Assert.Equal(1, _controls.Clears);
        var shown = _controls.Shown.Count;
        _artwork[Still1].SetResult([1]);
        _controls.Press(MediaButton.Pause);
        Assert.Equal(shown, _controls.Shown.Count);
        Assert.False(_controls.HasListeners);
    }

    [Fact]
    public async Task AFailedStartNeverShows()
    {
        _player.LoadBehaviour = _ => throw new PlayerException("broken file");
        var vm = Vm(E1);
        await vm.StartAsync(_player);

        Assert.Empty(_controls.Shown);
        Assert.False(_controls.HasListeners);
    }

    [Fact]
    public async Task ButtonsDriveThePlayer()
    {
        var vm = await Started(E1);
        var closed = 0;
        vm.Closed += () => closed++;

        _controls.Press(MediaButton.Pause);
        Assert.True(vm.IsPaused);
        _controls.Press(MediaButton.Play);
        Assert.False(vm.IsPaused);
        _controls.Press(MediaButton.TogglePlayPause);
        Assert.True(vm.IsPaused);

        _controls.Press(MediaButton.Previous);
        Assert.Equal(TimeSpan.Zero, _player.Seeks[^1]);

        _controls.Press(MediaButton.Next);
        await vm.PlayNextEpisodeCommand.ExecutionTask!;
        Assert.Equal("ep2", vm.CurrentItem.Id);

        _controls.Press(MediaButton.Stop);
        await vm.PendingClose!;
        Assert.Equal(1, closed);
    }

    private sealed class FakeMediaControls : IMediaControls
    {
        public List<NowPlaying> Shown { get; } = [];
        public NowPlaying? Last => Shown.Count == 0 ? null : Shown[^1];
        public int Clears { get; private set; }
        public bool HasListeners => ButtonPressed is not null;

        public event Action<MediaButton>? ButtonPressed;

        public void Show(NowPlaying nowPlaying) => Shown.Add(nowPlaying);

        public void Clear() => Clears++;

        public void Press(MediaButton button) => ButtonPressed?.Invoke(button);
    }
}
