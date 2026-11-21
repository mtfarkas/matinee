using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Features.Details;
using Matinee.Core;

namespace Matinee.App.Tests;

public sealed class DetailsViewTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    private static readonly AudioTrack Eng = new(1, "eng", "English", true);
    private static readonly AudioTrack Jpn = new(2, "jpn", "Japanese", false);
    private static readonly SubtitleTrack EngFull = new(3, "eng", "English - SUBRIP", false, false, false, null);

    [AvaloniaFact]
    public async Task TearingDownThePickersKeepsSeriesMemory()
    {
        var remembered = new TrackPreference("jpn", SubtitleMode.Full, "eng", "Basic");
        _f.Memory.Set("series-1", remembered);
        var item = new MediaItem("ep-1", "The Trial", MediaItemKind.Episode, "series-1", "Show", 2, 5, TimeSpan.FromMinutes(44), null, false);
        _f.Server.Details = _ => new MediaItemDetails(item, "Overview.", 2018, [], null,
            new PlaybackSource(item.Id, "ms", new Uri("http://fake/Videos/ep-1/stream"), new Dictionary<string, string>(),
                10_000_000, TimeSpan.FromMinutes(44), [Eng, Jpn], [EngFull], []));
        var page = new DetailsViewModel(item, _f.Context);
        await page.OnNavigatedToAsync(CancellationToken.None);

        var window = new Window { Width = 1200, Height = 900, Content = new DetailsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Content = null; // the page leaves: its ComboBoxes are torn down
        Dispatcher.UIThread.RunJobs();
        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(remembered, _f.Memory.Get("series-1"));
        Assert.Null(page.PendingSave);
    }

    [AvaloniaFact]
    public async Task EpisodePageShowsShowAndSeasonLinks()
    {
        var item = new MediaItem("ep-1", "The Return", MediaItemKind.Episode, "s1", "Dragon Ball", 2, 5, null, null, false,
            SeasonId: "season-2", SeasonName: "Season 2");
        _f.Server.Details = _ => new MediaItemDetails(item, null, null, [], null, null);
        var page = new DetailsViewModel(item, _f.Context);
        await page.OnNavigatedToAsync(CancellationToken.None);

        var window = new Window { Width = 1200, Height = 900, Content = new DetailsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var links = window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("link") && b.IsEffectivelyVisible).Select(b => (b.Content as TextBlock)?.Text).ToList();
        Assert.Equal(["Dragon Ball", "Season 2"], links);
        window.Close();
    }

    [AvaloniaFact]
    public async Task LongShowAndSeasonNamesAreCutShort()
    {
        var longName = string.Concat(Enumerable.Repeat("Very Long Show Name ", 20));
        var item = new MediaItem("ep-1", "The Return", MediaItemKind.Episode, "s1", longName, 2, 5, null, null, false,
            SeasonId: "season-2", SeasonName: longName);
        _f.Server.Details = _ => new MediaItemDetails(item, null, null, [], null, null);
        var page = new DetailsViewModel(item, _f.Context);
        await page.OnNavigatedToAsync(CancellationToken.None);

        var window = new Window { Width = 1200, Height = 900, Content = new DetailsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var links = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("link") && b.IsEffectivelyVisible).ToList();
        Assert.Equal(2, links.Count);
        Assert.All(links, l => Assert.True(l.Bounds.Width <= 400, $"link is {l.Bounds.Width} wide"));
        window.Close();
    }

    private sealed class NoActions : Matinee.App.Features.Cards.ICardActions
    {
        public void Open(MediaItem item) { }
        public Task PlayAsync(MediaItem item) => Task.CompletedTask;
        public Task SetPlayedAsync(MediaItem item, bool played) => Task.CompletedTask;
        public Task SetFavoriteAsync(MediaItem item, bool favorite) => Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task EpisodeRowStartsAtCurrentEpisode()
    {
        MediaItem Ep(int n) => new($"e{n}", $"Episode {n}", MediaItemKind.Episode, "s1", "Show", 1, n, null, null, false,
            SeasonId: "season-1", SeasonName: "Season 1");
        _f.Server.Episodes = _ => Enumerable.Range(1, 30).Select(Ep).ToList();
        var item = Ep(12);
        _f.Server.Details = _ => new MediaItemDetails(item, null, null, [], null, null);
        var page = new DetailsViewModel(item, _f.Context, new NoActions());
        await page.OnNavigatedToAsync(CancellationToken.None);
        await page.PendingSiblings!;

        var window = new Window { Width = 1200, Height = 900, Content = new DetailsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var row = window.GetVisualDescendants().OfType<Matinee.App.Features.Cards.CardRow>().Single();
        Assert.Equal(11 * 336, row.Scroller.Offset.X);
        window.Close();
    }
}
