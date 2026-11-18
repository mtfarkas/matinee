using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Matinee.App.Features.Player;

/// <summary>The owned, borderless, transparent window the controls are drawn in, kept over the video by
/// <see cref="Platform.Windows.OverlayLink"/> (which sets its window style). Keys pressed while it has focus go to the
/// same player handler as the main window's. Closing it on its own (Alt+F4 while it has focus) closes the main window
/// instead, so the video never keeps playing without its controls.</summary>
public sealed class PlayerOverlayWindow : Window
{
    public PlayerOverlayWindow()
    {
        Title = "Matinee";
        // See-through (1/255 alpha, still hit-tested): the theme's opaque window background would hide the video.
        Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(1, 0, 0, 0));
        Content = new PlayerOverlayView();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        // The overlay never activates itself (WS_EX_NOACTIVATE) and the empty video area takes no focus, so a click on
        // the video from another app would leave the keyboard there. Bring the app forward instead.
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (Owner is Window { IsActive: false } owner && !IsActive) owner.Activate();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        PointerExited += (_, _) => (DataContext as PlayerViewModel)?.OnPointerExited();
    }

    /// <summary>Set by the player view just before it closes the overlay itself.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        var ownerGoing = e.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown
            or WindowCloseReason.OSShutdown;
        if (!AllowClose && !ownerGoing && Owner is Window owner)
        {
            e.Cancel = true;
            owner.Close(); // stops playback first (MainWindow), then closes the app
        }
        base.OnClosing(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is PlayerViewModel player && player.HandleKey(e.Key, e.KeyModifiers)) e.Handled = true;
    }
}
