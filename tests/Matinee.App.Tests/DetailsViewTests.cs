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

    private async Task<(Window, DetailsViewModel)> ShowMovie(params MediaVersion[] versions)
    {
        var item = new MediaItem("m-1", "Arrival", MediaItemKind.Movie, null, null, null, null, TimeSpan.FromMinutes(116), null, false);
        var sources = versions.Select((v, i) => new PlaybackSource(item.Id, $"ms-{i}", new Uri($"http://fake/Videos/m-1/stream?mediaSourceId=ms-{i}"),
            new Dictionary<string, string>(), 10_000_000, TimeSpan.FromMinutes(116), [Eng], [EngFull], [], Version: v)).ToList();
        _f.Server.Details = _ => new MediaItemDetails(item, null, null, [], null, sources[0], sources);
        var page = new DetailsViewModel(item, _f.Context);
        await page.OnNavigatedToAsync(CancellationToken.None);
        var window = new Window { Width = 1200, Height = 900, Content = new DetailsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, page);
    }

    [AvaloniaFact]
    public async Task VersionPickerShowsOnlyWithSeveralVersions()
    {
        var (one, _) = await ShowMovie(new MediaVersion(null, 1920, 1080, "h264", "SDR", null, null));
        Assert.False(one.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "VersionPicker").IsVisible);
        one.Close();

        var (two, page) = await ShowMovie(
            new MediaVersion(null, 3840, 2160, "hevc", "HDR10", null, null), new MediaVersion(null, 1920, 1080, "h264", "SDR", null, null));
        var picker = two.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "VersionPicker");
        Assert.True(picker.IsVisible);
        var combo = picker.GetVisualDescendants().OfType<ComboBox>().Single();
        Assert.Equal(2, combo.ItemCount);
        Assert.Same(page.Versions[0], combo.SelectedItem);
        two.Close();
        Dispatcher.UIThread.RunJobs();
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

        var row = window.GetVisualDescendants().OfType<Matinee.App.Features.Cards.CardRow>().Single(r => r.IsEffectivelyVisible);
        Assert.Equal(11 * 336, row.Scroller.Offset.X);
        window.Close();
    }

    [AvaloniaFact]
    public async Task RichMovieShowsPeopleTrailerInfoAndSimilar()
    {
        var item = new MediaItem("m-1", "Arrival", MediaItemKind.Movie, null, null, null, null, TimeSpan.FromMinutes(116), null, false);
        _f.Server.Similar = _ => [new MediaItem("m-2", "Sicario", MediaItemKind.Movie, null, null, null, null, null, null, false)];
        _f.Server.Details = _ => new MediaItemDetails(item, "Overview.", 2016, ["Drama"], "PG-13", null)
        {
            Tagline = "Why are they here?",
            CommunityRating = 7.6,
            Studios = ["FilmNation"],
            People = [new Person("p-1", "Amy Adams", PersonKind.Actor, "Louise Banks", null)],
            RemoteTrailers = [new Uri("https://www.youtube.com/watch?v=x")],
        };
        var page = new DetailsViewModel(item, _f.Context, new NoActions());
        await page.OnNavigatedToAsync(CancellationToken.None);
        await page.PendingSimilar!;

        var window = new Window { Width = 1200, Height = 900, Content = new DetailsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var view = (DetailsView)window.Content!;
        Assert.True(view.FindControl<Control>("PeopleRow")!.IsVisible);
        Assert.True(view.FindControl<Control>("SimilarRow")!.IsVisible);
        Assert.True(view.FindControl<Control>("TrailerButton")!.IsVisible);
        Assert.Equal("★ 7.6", view.FindControl<TextBlock>("InfoLine")!.Text);
        Assert.Equal("Why are they here?", view.FindControl<TextBlock>("Tagline")!.Text);
        Assert.Contains(window.GetVisualDescendants().OfType<Matinee.App.Features.Cards.PersonCard>(), c => c.IsVisible);
        window.Close();
    }
}
