using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Matinee.App.Navigation;

namespace Matinee.App;

/// <summary>
/// Key handling: while playing, every key goes to the player first (tunnel, so a hidden focused control can't take
/// Space or the arrows). Otherwise Esc goes back on the bubble route, so an open ComboBox dropdown or flyout consumes
/// it first; Alt+Left and mouse back stay on the tunnel route.
/// </summary>
public partial class MainWindow : Window
{
    private RootViewModel? _root;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private bool _closeAfterPlayer;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyDownBubble, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
    }

    private RootViewModel? Root => DataContext as RootViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_root is not null) _root.PropertyChanged -= OnRootPropertyChanged;
        _root = Root;
        if (_root is not null) _root.PropertyChanged += OnRootPropertyChanged;
    }

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (Root?.Player is { } player)
        {
            // Alt+Left is "back" everywhere: while playing, that closes the player.
            if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Alt) e.Handled = Root.TryGoBack();
            else if (player.HandleKey(e.Key, e.KeyModifiers)) e.Handled = true;
            return;
        }
        if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Alt && Root?.TryGoBack() == true) e.Handled = true;
    }

    private void OnKeyDownBubble(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Root is { Player: null } root && root.TryGoBack()) e.Handled = true;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed && Root?.TryGoBack() == true) e.Handled = true;
    }

    /// <summary>Fullscreen playback: remember the window state to restore when leaving it (or the player).</summary>
    private void OnRootPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(RootViewModel.IsFullscreenPlayback) || _root is null) return;
        if (_root.IsFullscreenPlayback)
        {
            if (WindowState != WindowState.FullScreen) _stateBeforeFullscreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
        else if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullscreen;
        }
    }

    /// <summary>Closing while playing: stop first (reports the stop, at most a few seconds, and destroys mpv before its
    /// window), then close.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (Root?.Player is { } player && !_closeAfterPlayer)
        {
            e.Cancel = true;
            _ = ClosePlayerThenWindowAsync(player);
        }
        base.OnClosing(e);
    }

    private async Task ClosePlayerThenWindowAsync(Features.Player.PlayerViewModel player)
    {
        try
        {
            await player.CloseAsync();
        }
        finally
        {
            // Whatever happened while stopping, the next close goes through.
            _closeAfterPlayer = true;
            Dispatcher.UIThread.Post(Close);
        }
    }
}
