using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Matinee.App.Platform.Windows;
using Matinee.App.Diagnostics;

namespace Matinee.App.Features.Player;

/// <summary>
/// The player inside the main window.
/// Windows: the native video window mpv draws into. Once attached it opens the controls overlay window and links it to
/// the main window. It's removed only after the player has closed (mpv destroyed), so the video window always outlives
/// mpv.
/// Linux: <see cref="MpvGlView"/> (mpv's render API) with the controls laid over it in the same window; the render
/// context is freed before mpv is destroyed (see <see cref="MpvGlView.DetachAsync"/>).
/// </summary>
public sealed class PlayerView : UserControl
{
    private const double TitleBarHeight = 40;
    private readonly Control _video;
    private PlayerViewModel? _vm;
    private nint _pendingHwnd;
    private bool _started;
    private PlayerOverlayWindow? _overlay;
    private OverlayLink? _link;
    private readonly MpvGlView? _glView;

    public PlayerView()
    {
        Background = Brushes.Black;
        if (OperatingSystem.IsWindows())
        {
            var host = new VideoHost();
            host.ChildCreated += OnVideoWindowCreated;
            host.LayoutUpdated += (_, _) =>
            {
                if (OperatingSystem.IsWindows()) _link?.Sync(); // the spike resynced on the video host's layout too
            };
            _video = host;
        }
        else
        {
            _glView = new MpvGlView();
            var controls = new PlayerOverlayView();
            // What the overlay window does on Windows: the mouse back button closes the player, leaving hides the controls.
            controls.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (!e.GetCurrentPoint(controls).Properties.IsXButton1Pressed || _vm is null) return;
                e.Handled = true;
                _vm.CloseAsync().Forget();
            }, RoutingStrategies.Tunnel);
            controls.PointerExited += (_, _) => _vm?.OnPointerExited();
            _video = new Grid { Children = { _glView, controls } };
        }
        Content = _video;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        _vm = DataContext as PlayerViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelPropertyChanged;
        if (_overlay is not null) _overlay.DataContext = _vm;
        TryStart();
    }

    private void OnVideoWindowCreated(nint hwnd)
    {
        _pendingHwnd = hwnd;
        TryStart();
    }

    private void TryStart()
    {
        if (_started || _vm is null) return;
        if (_glView is not null)
        {
            if (TopLevel.GetTopLevel(this) is null) return; // not in a window yet
            _started = true;
            _vm.StartWithAsync(new GlVideoTarget(_glView)).Forget();
            return;
        }
        if (_pendingHwnd == 0) return;
        _started = true;
        _vm.StartWithAsync(new NativeWindowTarget(_pendingHwnd)).Forget();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_glView is not null)
        {
            TryStart();
            return;
        }
        if (!OperatingSystem.IsWindows()) return;
        if (TopLevel.GetTopLevel(this) is not Window main || main.TryGetPlatformHandle()?.HandleDescriptor != "HWND") return;
        _overlay = new PlayerOverlayWindow { DataContext = _vm };
        _link = new OverlayLink(main, _overlay) { TopInsetDip = InsetFor(_vm) };
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_overlay is not null) _overlay.AllowClose = true;
        if (OperatingSystem.IsWindows()) _link?.Dispose();
        _link = null;
        _overlay = null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (OperatingSystem.IsWindows() && e.PropertyName == nameof(PlayerViewModel.IsFullscreen) && _link is not null)
            _link.TopInsetDip = InsetFor(_vm);
    }

    private static double InsetFor(PlayerViewModel? vm) => vm is { IsFullscreen: true } ? 0 : TitleBarHeight;
}
