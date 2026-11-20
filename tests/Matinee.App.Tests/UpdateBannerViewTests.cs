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

    private sealed class NoLauncher : IUpdaterLauncher
    {
        public bool TryLaunch(UpdaterArgs args, string installFolder) => false;
    }

    private static Window Show(BannerState state, int percent = 0, bool needsAdmin = false)
    {
        var temp = Path.GetTempPath();
        var service = new UpdateService(new UpdateChecker(new NoSource(), "-"), new NoSource(), new AppVersion(0, 6, 0), "win-x64",
            temp, temp, temp, new NoLauncher(), new FakeTimeProvider(), (_, _) => { });
        var banner = new UpdateBannerViewModel(service, () => false, () => Task.CompletedTask, 1);
        banner.Preview(state, percent: percent, needsAdmin: needsAdmin);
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
}
