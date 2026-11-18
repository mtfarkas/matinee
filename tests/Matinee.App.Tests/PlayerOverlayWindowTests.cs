using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Matinee.App.Features.Player;

namespace Matinee.App.Tests;

public class PlayerOverlayWindowTests
{
    [AvaloniaFact]
    public void ClosingTheOverlayClosesTheMainWindowInstead()
    {
        // Alt+F4 while the overlay has focus would otherwise close only the controls and leave the video playing.
        var main = new Window();
        var mainClosing = 0;
        main.Closing += (_, e) =>
        {
            mainClosing++;
            e.Cancel = true; // keep it open for the assertions
        };
        main.Show();
        var overlay = new PlayerOverlayWindow();
        overlay.Show(main);

        overlay.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.True(overlay.IsVisible);
        Assert.Equal(1, mainClosing);
    }

    [AvaloniaFact]
    public void OverlayClosesWhenAllowed()
    {
        var main = new Window();
        main.Show();
        var overlay = new PlayerOverlayWindow();
        overlay.Show(main);

        overlay.AllowClose = true;
        overlay.Close();

        Assert.False(overlay.IsVisible);
    }

    [AvaloniaFact]
    public void OverlayClosesWithItsOwner()
    {
        var main = new Window();
        main.Show();
        var overlay = new PlayerOverlayWindow();
        overlay.Show(main);

        main.Close();

        Assert.False(overlay.IsVisible);
        Assert.False(main.IsVisible);
    }
}
