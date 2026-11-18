using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Matinee.App.Features.Player;

/// <summary>The owned, borderless, transparent window the controls are drawn in, kept over the video by
/// <see cref="Platform.Windows.OverlayLink"/> (which sets its window style). Keys pressed while it has focus go to the
/// same player handler as the main window's.</summary>
public sealed class PlayerOverlayWindow : Window
{
    public PlayerOverlayWindow()
    {
        Title = "Matinee";
        Content = new PlayerOverlayView();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        PointerExited += (_, _) => (DataContext as PlayerViewModel)?.OnPointerExited();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is PlayerViewModel player && player.HandleKey(e.Key, e.KeyModifiers)) e.Handled = true;
    }
}
