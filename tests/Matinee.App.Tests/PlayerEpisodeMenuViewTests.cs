using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Features.Player;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Settings;
using Matinee.Core.Tracks;
using Matinee.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

/// <summary>The episode flyout in the real overlay view: where it scrolls, and what a list refresh keeps.</summary>
public sealed class PlayerEpisodeMenuViewTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeMediaServer _server = new();
    private readonly FakePlayer _player = new();
    private readonly List<MediaItem> _episodes = [];

    public PlayerEpisodeMenuViewTests()
    {
        for (var i = 1; i <= 8; i++) _episodes.Add(Ep(1, i));
        for (var i = 1; i <= 10; i++) _episodes.Add(Ep(2, i));
        for (var i = 1; i <= 3; i++) _episodes.Add(Ep(3, i));
        _server.Episodes = _ => _episodes.ToList();
        _server.Sources = id => Source(id);
    }

    public void Dispose() => _dir.Dispose();

    private static MediaItem Ep(int season, int n) =>
        new($"s{season}e{n}", $"Episode {n}", MediaItemKind.Episode, "series-1", "Show", season, n, TimeSpan.FromMinutes(24), null,
            false, Overview: "Two lines of overview, give or take, so the rows have their real height in the menu.");

    private string? _audioTitle;

    private PlaybackSource Source(string id) => new(id, "ms", new Uri($"http://fake/{id}"),
        new Dictionary<string, string>(), null, TimeSpan.FromMinutes(24), [new AudioTrack(1, "jpn", _audioTitle, true)], [], []);

    private MediaItem Episode(string id) => _episodes.First(e => e.Id == id);

    private async Task<(PlayerViewModel Vm, PlayerOverlayView View)> Show(string currentId)
    {
        var memory = new TrackMemoryStore(_dir.Path);
        var settings = new SettingsStore(_dir.Path);
        var time = new FakeTimeProvider();
        var current = Episode(currentId);
        var vm = new PlayerViewModel(new PlayRequest(current, Source(current.Id), new TrackSelection(1, null), TimeSpan.Zero),
            p => new PlaybackSession(p, _server, new PlaybackPlanner(_server, memory, () => AppSettings.Default.DefaultTracks),
                memory, settings.Load, time, a => a()),
            settings, time, a => a());
        await vm.StartAsync(_player);
        var view = new PlayerOverlayView { DataContext = vm };
        new Window { Width = 1280, Height = 720, Content = view }.Show();
        vm.OnPointerMoved();
        Pump();
        return (vm, view);
    }

    private static void Pump()
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static Flyout Menu(PlayerOverlayView view) => (Flyout)view.FindControl<Button>("EpisodesButton")!.Flyout!;

    private static void Open(PlayerOverlayView view)
    {
        var button = view.FindControl<Button>("EpisodesButton")!;
        button.Flyout!.ShowAt(button);
        Pump();
    }

    private static ScrollViewer Scroll(PlayerOverlayView view) => view.FindControl<ScrollViewer>("EpisodesScroll")!;

    /// <summary>The control's top and bottom within the menu's viewport.</summary>
    private static (double Top, double Bottom) InViewport(PlayerOverlayView view, Visual control)
    {
        var scroll = Scroll(view);
        var top = control.TranslatePoint(default, scroll)!.Value.Y;
        return (top, top + control.Bounds.Height);
    }

    private static void AssertInView(PlayerOverlayView view, Visual control)
    {
        var (top, bottom) = InViewport(view, control);
        Assert.InRange(top, 0, Scroll(view).Viewport.Height);
        Assert.InRange(bottom, 0, Scroll(view).Viewport.Height);
    }

    private static Button CurrentRow(PlayerOverlayView view) =>
        Scroll(view).GetVisualDescendants().OfType<Button>().First(b => b.DataContext is EpisodeEntry { IsCurrent: true });

    private static Expander SeasonHeader(PlayerOverlayView view, string title) =>
        Scroll(view).GetVisualDescendants().OfType<Expander>().First(x => x.DataContext is SeasonGroup g && g.Title == title);

    [AvaloniaFact]
    public async Task OpensScrolledToTheCurrentEpisode()
    {
        var (_, view) = await Show("s2e7");

        Open(view);

        Assert.True(Scroll(view).Offset.Y > 0);
        AssertInView(view, CurrentRow(view));
    }

    [AvaloniaFact]
    public async Task CollapsedCurrentSeasonOpensScrolledToItsHeader()
    {
        var (vm, view) = await Show("s2e7");
        Open(view);
        vm.EpisodeMenu[0].IsExpanded = true;  // Season 1 open: its rows push Season 2 below the fold at the top
        vm.EpisodeMenu[1].IsExpanded = false; // the current season, collapsed by the user
        Scroll(view).Offset = default;
        Menu(view).Hide();
        Pump();

        Open(view);

        AssertInView(view, SeasonHeader(view, "Season 2"));
    }

    [AvaloniaFact]
    public async Task ListRefreshWhileOpenKeepsOpenSeasonsAndScroll()
    {
        var (vm, view) = await Show("s2e6");
        // Switch to the next episode with its list refetch held, so the refresh lands while the menu is open.
        var hold = new TaskCompletionSource();
        _server.BeforeCall = (member, _) => member == nameof(IMediaServer.GetEpisodesAsync) ? hold.Task : Task.CompletedTask;
        await vm.PlayEpisodeCommand.ExecuteAsync(Episode("s2e7"));
        Pump();
        Open(view);
        vm.EpisodeMenu[0].IsExpanded = true; // the user opens Season 1 and scrolls a bit
        Pump();
        Scroll(view).Offset = new Vector(0, 100);
        Pump();
        var menu = vm.EpisodeMenu;

        hold.SetResult();
        await Wait.Until(() =>
        {
            Pump();
            return !ReferenceEquals(menu, vm.EpisodeMenu);
        }, "the refreshed episode list");
        Pump();

        Assert.NotSame(menu, vm.EpisodeMenu); // the refresh did land
        Assert.True(vm.EpisodeMenu[0].IsExpanded);
        Assert.Equal(100, Scroll(view).Offset.Y, 1);
    }

    [AvaloniaFact]
    public async Task NewEpisodeWhileOpenIsScrolledTo()
    {
        var (vm, view) = await Show("s2e6");
        Open(view);
        Scroll(view).Offset = default; // the user scrolled up to the top; Season 2's later rows are below the fold
        Pump();

        await vm.PlayNextEpisodeCommand.ExecuteAsync(null); // Next, with the menu still open
        Pump();

        Assert.True(Menu(view).IsOpen);
        Assert.Equal("s2e7", CurrentRow(view).DataContext is EpisodeEntry e ? e.Episode.Id : null);
        AssertInView(view, CurrentRow(view));
    }

    [AvaloniaFact]
    public async Task TrackMenuShowsLongTrackNamesInFull()
    {
        const string longTitle = "2012 5.1 US Blu-Ray (Kikuchi Scoring, Remastered Dialogue and Effects Mix)";
        _audioTitle = longTitle;
        var (_, view) = await Show("s1e1");
        var button = view.FindControl<Button>("TracksButton")!;
        button.Flyout!.ShowAt(button);
        Pump();

        var lists = ((Control)((Flyout)button.Flyout).Content!).GetVisualDescendants().OfType<ListBox>().ToList();
        var labels = lists.SelectMany(l => l.GetVisualDescendants().OfType<TextBlock>()).ToList();
        var label = Assert.Single(labels, t => t.Text?.Contains("Kikuchi") == true);
        Assert.True(label.TextLayout.WidthIncludingTrailingWhitespace <= label.Bounds.Width + 0.5, "the name is cut off");
        Assert.Contains("Remastered Dialogue and Effects Mix", label.Text);
        // The menu opens whole: no sideways scroll hiding part of the audio column.
        var presenter = ((Control)((Flyout)button.Flyout).Content!).FindAncestorOfType<FlyoutPresenter>()!;
        var scroll = presenter.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
            $"the menu is {scroll.Extent.Width:0} wide in a {scroll.Viewport.Width:0} view");
    }
}
