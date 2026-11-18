using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Features.Cards;
using Matinee.App.Features.Home;
using Matinee.App.Features.Series;
using Matinee.App.Features.Shell;
using Matinee.App.Navigation;
using Matinee.Core;

namespace Matinee.App.Tests;

/// <summary>Headless checks of look-and-feel behaviour the user reported.</summary>
public sealed class LayoutBehaviourTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    private static Window Show(Control content, double width = 1280, double height = 800)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static MediaItem Movie(int i) => new($"m{i}", $"Movie {i}", MediaItemKind.Movie, null, null, null, null, null, null, false);

    private static MediaItem Episode(int n) =>
        new($"e{n}", $"Episode {n}", MediaItemKind.Episode, "s", "Show", 1, n, TimeSpan.FromMinutes(24), null, false);

    [AvaloniaFact]
    public void HoveringACardHighlightsItsArtwork()
    {
        var shell = new ShellViewModel(_f.Context);
        var card = new PosterCard { DataContext = new MediaCardViewModel(Movie(1), CardShape.Poster, shell) };
        Show(card);
        var button = card.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("card"));
        var art = card.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("card"));
        var restBrush = art.BorderBrush;

        ((IPseudoClasses)button.Classes).Set(":pointerover", true);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(((ISolidColorBrush)Application.Current!.FindResource("AccentBrush")!).Color, ((ISolidColorBrush)art.BorderBrush!).Color);
        Assert.NotEqual(restBrush, art.BorderBrush);
        Assert.Equal(new Thickness(0, 0, 0, 3), art.BorderThickness); // a bar along the bottom edge only
    }

    [AvaloniaFact]
    public async Task HomeRowScrollBarsStayBelowCardTitles()
    {
        _f.Server.Libraries = [new MediaLibrary("lib", "Movies", LibraryKind.Movies)];
        _f.Server.Latest = _ => Enumerable.Range(0, 16).Select(Movie).ToList(); // wider than the window
        var shell = new ShellViewModel(_f.Context);
        var home = new HomeViewModel(_f.Context, shell);
        await home.OnNavigatedToAsync(CancellationToken.None);
        var view = new HomeView { DataContext = home };
        Show(view);

        var bar = view.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Horizontal);
        var barTop = bar.TranslatePoint(new Point(0, 0), view)!.Value.Y;
        var titles = view.GetVisualDescendants().OfType<PosterCard>().First().GetVisualDescendants().OfType<TextBlock>().ToList();
        var titleBottom = titles.Max(t => t.TranslatePoint(new Point(0, t.Bounds.Height), view)!.Value.Y);

        Assert.True(barTop >= titleBottom + 4, $"scroll bar top {barTop} is less than 4 px below title bottom {titleBottom}");
    }

    [AvaloniaFact]
    public async Task HomeRowScrollBarsDoNotThickenOnHover()
    {
        _f.Server.Libraries = [new MediaLibrary("lib", "Movies", LibraryKind.Movies)];
        _f.Server.Latest = _ => Enumerable.Range(0, 16).Select(Movie).ToList();
        var shell = new ShellViewModel(_f.Context);
        var home = new HomeViewModel(_f.Context, shell);
        await home.OnNavigatedToAsync(CancellationToken.None);
        var view = new HomeView { DataContext = home };
        Show(view);
        var bar = view.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Horizontal);
        var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
        var before = (bar.Bounds.Height, thumb.Bounds.Height);

        ((IPseudoClasses)bar.Classes).Set(":pointerover", true);
        bar.SetValue(ScrollBar.AllowAutoHideProperty, false); // what Fluent's expanded state reacts to as well
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, (bar.Bounds.Height, thumb.Bounds.Height));
        Assert.InRange(thumb.Bounds.Height, 1, 6);
    }

    [AvaloniaFact]
    public async Task PageScrollBarsAreThinAndDoNotThicken()
    {
        _f.Server.Episodes = _ => Enumerable.Range(1, 120).Select(Episode).ToList();
        var shell = new ShellViewModel(_f.Context);
        var season = new SeasonViewModel(
            new MediaItem("season-1", "Season 1", MediaItemKind.Season, "s", "Show", 1, null, null, null, false),
            _f.Context, shell, ct => _f.Server.GetEpisodesAsync("s", ct));
        await season.OnNavigatedToAsync(CancellationToken.None);
        var view = new SeasonView { DataContext = season };
        Show(view);
        var bar = view.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Vertical && b.IsVisible);
        var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
        var before = (bar.Bounds.Width, thumb.Bounds.Width);

        ((IPseudoClasses)bar.Classes).Set(":pointerover", true);
        bar.SetValue(ScrollBar.AllowAutoHideProperty, false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, (bar.Bounds.Width, thumb.Bounds.Width));
        Assert.InRange(thumb.Bounds.Width, 1, 6);
        Assert.True(thumb.Bounds.Height > 10); // a real thumb, not collapsed
    }

    [AvaloniaFact]
    public async Task GoingBackToASeasonKeepsItsScrollPosition()
    {
        _f.Server.Episodes = _ => Enumerable.Range(1, 120).Select(Episode).ToList();
        _f.Server.Details = id => new MediaItemDetails(Episode(1), null, null, [], null, null);
        var shell = new ShellViewModel(_f.Context);
        var season = new SeasonViewModel(
            new MediaItem("season-1", "Season 1", MediaItemKind.Season, "s", "Show", 1, null, null, null, false),
            _f.Context, shell, ct => _f.Server.GetEpisodesAsync("s", ct));
        var host = new ContentControl();
        host.Bind(ContentControl.ContentProperty, new Avalonia.Data.Binding(nameof(Navigator.Current)) { Source = shell.Pages });
        Show(host);
        shell.Pages.Push(season);
        await season.CurrentLoad!;
        Dispatcher.UIThread.RunJobs();

        var scroller = host.GetVisualDescendants().OfType<ScrollViewer>().First();
        scroller.Offset = new Vector(0, 3000);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3000, scroller.Offset.Y, 1);

        season.Episodes[40].OpenCommand.Execute(null); // opens the episode's details
        Dispatcher.UIThread.RunJobs();
        shell.TryGoBack();
        Dispatcher.UIThread.RunJobs();

        var after = host.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.Equal(3000, after.Offset.Y, 1);
    }

    [AvaloniaFact]
    public void WatchedTickFitsInsideItsBadge()
    {
        var shell = new ShellViewModel(_f.Context);
        var watched = Movie(1) with { Played = true };
        foreach (Control card in new Control[]
                 {
                     new PosterCard { DataContext = new MediaCardViewModel(watched, CardShape.Poster, shell) },
                     new LandscapeCard { DataContext = new MediaCardViewModel(watched, CardShape.Landscape, shell) },
                 })
        {
            Show(card);
            var badge = card.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("watched"));
            var tick = badge.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();

            // Drawn in the badge's own coordinates: no stretching, and the stroke stays inside the circle.
            Assert.Equal(Stretch.None, tick.Stretch);
            var ink = tick.Data!.Bounds.Inflate(tick.StrokeThickness / 2);
            var radius = badge.Bounds.Width / 2;
            foreach (var corner in new[] { ink.TopLeft, ink.TopRight, ink.BottomLeft, ink.BottomRight })
                Assert.True(Point.Distance(corner, new Point(radius, radius)) <= radius, $"{corner} is outside the badge");
        }
    }
}
