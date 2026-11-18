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
        Content = new PlayerOverlayView();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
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
