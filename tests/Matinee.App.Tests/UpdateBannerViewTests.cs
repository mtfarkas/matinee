using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Updates;
using Matinee.Update;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class UpdateBannerViewTests
{
    private sealed class NoSource : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => throw new NotSupportedException();

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class NoLauncher : ISetupLauncher
    {
        public Task<int>? TryStart(string setup, IReadOnlyList<string> args, string installFolder) => null;
    }

    private static UpdateBannerViewModel Banner(BannerState state, int percent = 0, bool needsAdmin = false)
    {
        var temp = Path.GetTempPath();
        var service = new UpdateService(new UpdateChecker(new NoSource(), "-"), new NoSource(), new AppVersion(0, 6, 0), "win-x64",
            temp, temp, temp, new NoLauncher(), () => false, new FakeTimeProvider(), (_, _) => { });
        var banner = new UpdateBannerViewModel(service, () => false, () => Task.CompletedTask);
        banner.Preview(state, percent: percent, needsAdmin: needsAdmin);
        return banner;
    }

    private static Window Show(BannerState state, int percent = 0, bool needsAdmin = false)
    {
        var banner = Banner(state, percent, needsAdmin);
        var window = new Window { Width = 900, Height = 200, Content = new UpdateBanner { DataContext = banner } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<string?> VisibleButtons(Window window) => window.GetVisualDescendants().OfType<Button>()
        .Where(b => b.IsEffectivelyVisible).Select(b => (b.Content as string) ?? (b.Content as StackPanel)?.Children.OfType<TextBlock>().First().Text).ToList();

    [AvaloniaFact]
    public void AvailableShowsTextUpdateAndLater()
    {
        var window = Show(BannerState.Available);

        Assert.Equal("Matinee 0.7.0 is available.", window.FindDescendantOfType<TextBlock>()!.Text);
        Assert.Equal(["Update now", "Later"], VisibleButtons(window));
        window.Close();
    }

    [AvaloniaFact]
    public void DownloadingShowsProgressAndCancel()
    {
        var window = Show(BannerState.Downloading, percent: 42);

        Assert.Equal("Downloading Matinee 0.7.0… 42%", window.FindDescendantOfType<TextBlock>()!.Text);
        Assert.Equal(["Cancel"], VisibleButtons(window));
        Assert.True(window.FindDescendantOfType<ProgressBar>()!.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void FailedShowsRetry()
    {
        var window = Show(BannerState.Failed);

        Assert.Equal(["Retry", "Later"], VisibleButtons(window));
        window.Close();
    }

    /// <summary>Item 53: the banner owns a row above the page, so it pushes the page down instead of covering its top.</summary>
    [AvaloniaFact]
    public void TheBannerPushesThePageDownInsteadOfCoveringIt()
    {
        using var dir = new TempDir();
        var http = new Jellyfin.Tests.StubHttpHandler();
        var services = AppServices.Create(new AppEnvironment(dir.Path, new InMemorySecretStore(), http, http, TimeProvider.System));
        var window = new MainWindow { DataContext = services.Root };
        window.Show();
        services.Root.Update = Banner(BannerState.Available);
        Dispatcher.UIThread.RunJobs();

        var banner = window.FindControl<ContentControl>("UpdateHost")!;
        var page = window.FindControl<ContentControl>("ShellHost")!;
        Assert.True(banner.IsEffectivelyVisible);
        var bannerBottom = banner.TranslatePoint(new Avalonia.Point(0, banner.Bounds.Height), window)!.Value.Y;
        var pageTop = page.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
        Assert.True(pageTop >= bannerBottom, $"The page starts at {pageTop}, above the banner's bottom ({bannerBottom}).");

        // Hidden, the row takes no room: the page starts right under the title bar.
        services.Root.Update.Preview(BannerState.Hidden);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(window.FindControl<Grid>("TitleBar")!.Bounds.Height, page.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y);
        window.Close();
    }
}
