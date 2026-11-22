using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Features.Player;

namespace Matinee.App.Tests;

/// <summary>The layout without Matinee's custom title bar (Linux; later perhaps Windows) against the Windows layout.</summary>
public sealed class SystemTitleBarTests
{
    private static (PlayerFixture Fixture, MainWindow Window) Open(bool useSystemTitleBar)
    {
        var f = new PlayerFixture(useSystemTitleBar);
        var window = new MainWindow { DataContext = f.Root };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (f, window);
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Concat(root.GetLogicalDescendants().OfType<T>()).First(c => c.Name == name);

    [AvaloniaFact]
    public async Task WindowsLayoutUnchanged()
    {
        var (f, window) = Open(useSystemTitleBar: false);
        using (f)
        {
            await f.OpenDetailsAsync();
            await f.PlayAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.True(window.ExtendClientAreaToDecorationsHint);
            Assert.True(Named<Grid>(window, "TitleBar").IsVisible);
            Assert.Equal("Matinee", window.Title);
        }
    }

    [AvaloniaFact]
    public async Task SystemLayout()
    {
        var (f, window) = Open(useSystemTitleBar: true);
        using (f)
        {
            Assert.False(window.ExtendClientAreaToDecorationsHint);
            Assert.False(Named<Grid>(window, "TitleBar").IsVisible);
            Assert.Equal("Matinee", window.Title);

            await f.OpenDetailsAsync();
            await f.PlayAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(f.Root.TitleText, window.Title);
            Assert.NotEqual("Matinee", window.Title);
        }
    }

    [AvaloniaFact]
    public async Task RailBackButtonGoesBack()
    {
        var (f, window) = Open(useSystemTitleBar: true);
        using (f)
        {
            await f.OpenDetailsAsync();
            Dispatcher.UIThread.RunJobs();

            var back = Named<Button>(window, "RailBackButton");
            Assert.True(back.IsVisible);
            back.Command!.Execute(back.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.False(f.Root.CanGoBack);
            Assert.False(back.IsVisible);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlayerBackButtonCloses(bool fullscreen)
    {
        using var f = new PlayerFixture(useSystemTitleBar: true);
        await f.OpenDetailsAsync();
        var player = await f.PlayAsync();
        if (fullscreen) player.ToggleFullscreenCommand.Execute(null);
        var controls = new PlayerOverlayView { DataContext = player };
        var window = new Window { Content = controls };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var back = Named<Button>(controls, "PlayerBackButton");
        Assert.True(back.IsVisible);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)back.Command!).ExecuteAsync(null);

        Assert.Null(f.Root.Player);
        window.Close();
    }

    [AvaloniaFact]
    public async Task PlayerBackButtonHiddenWithCustomTitleBar()
    {
        using var f = new PlayerFixture(useSystemTitleBar: false);
        await f.OpenDetailsAsync();
        var player = await f.PlayAsync();
        var controls = new PlayerOverlayView { DataContext = player };
        var window = new Window { Content = controls };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.False(Named<Button>(controls, "PlayerBackButton").IsVisible);
        window.Close();
    }
}
