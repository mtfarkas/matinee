using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace VideoOverlaySpike;

/// <summary>Main window: the video child HWND fills it; an owned transparent overlay window sits on top.</summary>
internal sealed class MainWindow : Window
{
    private readonly VideoHost _video = new();
    private readonly Mpv _mpv = new();
    private OverlayWindow? _overlay;
    private nint _overlayHwnd;
    private nint _mainHwnd;
    private int _syncCount;
    private int _mouseActivateHits;
    private static readonly string FocusLog = Path.Combine(AppContext.BaseDirectory, "focus.log");
    private const uint WM_WINDOWPOSCHANGED = 0x0047, WM_MOUSEACTIVATE = 0x0021, WM_NCACTIVATE = 0x0086, WM_ACTIVATE = 0x0006;
    private const nint WA_INACTIVE = 0;
    private bool _overlayTakingActivation;

    public MainWindow()
    {
        Title = "Matinee video overlay spike";
        Width = 1280;
        Height = 720;
        Background = Brushes.Black;
        Content = _video;

        _video.ChildCreated += StartMpv;
        _video.ChildDestroying += () => _mpv.Dispose();

        Opened += (_, _) => OpenOverlay();
        PositionChanged += (_, _) => SyncOverlay("PositionChanged");
        Resized += (_, _) => SyncOverlay("Resized");
        ScalingChanged += (_, _) => SyncOverlay("ScalingChanged");
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            SyncOverlay("WindowState");
            // Fullscreen/maximize finish over several messages; settle once more after they are processed.
            Dispatcher.UIThread.Post(() => SyncOverlay("WindowState+post"), DispatcherPriority.Background);
        };
        // The video host's own bounds change after layout (e.g. after a DPI change); resync then too.
        _video.LayoutUpdated += (_, _) => SyncOverlay("LayoutUpdated");
        KeyDown += (_, e) => HandleKey(e, "main");
        File.WriteAllText(FocusLog, "");
        Deactivated += (_, _) => File.AppendAllText(FocusLog,
            $"=== main Deactivated {DateTime.Now:HH:mm:ss.fff} mouseActivateHits={_mouseActivateHits}\n{Environment.StackTrace}\n");
    }

    public Mpv Player => _mpv;

    private void StartMpv(nint hwnd)
    {
        _mpv.SetOption("wid", hwnd.ToString());
        _mpv.SetOption("vo", "gpu-next");
        _mpv.SetOption("gpu-api", "d3d11");
        _mpv.SetOption("hwdec", "auto-safe");
        _mpv.SetOption("osc", "no");
        _mpv.SetOption("input-default-bindings", "no");
        _mpv.SetOption("input-vo-keyboard", "no");
        _mpv.SetOption("keep-open", "yes");
        _mpv.SetOption("cache", "yes");
        _mpv.SetOption("demuxer-max-bytes", "300MiB");
        _mpv.SetOption("log-file", Path.Combine(AppContext.BaseDirectory, "mpv.log"));

        var (source, header) = ResolveSource();
        _mpv.Initialize();
        // "append" adds one list item verbatim, so the commas inside the header aren't split.
        // (The "-append" option suffix is command-line only; mpv_set_option_string rejects it.)
        if (header is not null)
            _mpv.Command("change-list", "http-header-fields", "append", header);
        if (source is not null) _mpv.Command("loadfile", source);
    }

    private static (string? source, string? header) ResolveSource()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1) return (args[1], null);

        var url = Environment.GetEnvironmentVariable("MATINEE_SPIKE_URL");
        var token = Environment.GetEnvironmentVariable("MATINEE_SPIKE_TOKEN");
        if (string.IsNullOrWhiteSpace(url)) return (null, null);
        var header = string.IsNullOrWhiteSpace(token)
            ? null
            : $"Authorization: MediaBrowser Client=\"Matinee\", Device=\"Spike\", DeviceId=\"matinee-spike\", Version=\"0.0.1\", Token=\"{token}\"";
        return (url, header);
    }

    private void OpenOverlay()
    {
        _overlay = new OverlayWindow(this);
        _overlay.KeyDown += (_, e) => HandleKey(e, "overlay");
        _mainHwnd = TryGetPlatformHandle()?.Handle ?? 0;
        // Synchronous resync on every real move/size of the main window (fires inside the modal
        // move/size loop and on maximize/fullscreen before Avalonia's own layout pass).
        Win32Properties.AddWndProcHookCallback(this, (nint h, uint msg, nint w, nint l, ref bool handled) =>
        {
            if (msg == WM_WINDOWPOSCHANGED) SyncOverlay("WM_WINDOWPOSCHANGED");
            // Avalonia's click handling calls SetFocus on the overlay (WindowImpl.ShouldTakeFocusOnClick is
            // internal; only popups turn it off), which activates it despite MA_NOACTIVATE. So treat
            // main+overlay as one unit: when the overlay is taking activation, keep our frame painted active.
            if (msg == WM_NCACTIVATE && w == 0 && _overlayTakingActivation)
            {
                _overlayTakingActivation = false;
                handled = true;
                return 1; // TRUE without default processing: frame stays drawn as active
            }
            return 0;
        });
        Win32Properties.AddWndProcHookCallback(_overlay, (nint h, uint msg, nint w, nint l, ref bool handled) =>
        {
            switch (msg)
            {
                case WM_MOUSEACTIVATE:
                    _mouseActivateHits++;
                    _overlayTakingActivation = true; // Avalonia's SetFocus follows on the button-down
                    break;
                case WM_ACTIVATE when (w & 0xFFFF) == WA_INACTIVE && l != _mainHwnd:
                    // Overlay lost activation to another app: let the main frame paint inactive now.
                    Win32.SendMessage(_mainHwnd, WM_NCACTIVATE, 0, 0);
                    break;
            }
            return 0;
        });
        _overlay.Opened += (_, _) =>
        {
            _overlayHwnd = _overlay.TryGetPlatformHandle()?.Handle ?? 0;
            if (Environment.GetEnvironmentVariable("MATINEE_SPIKE_ACTIVATE") != "1" && _overlayHwnd != 0)
            {
                // Keep activation (and the keyboard) on the main window when the overlay is clicked.
                var ex = Win32.GetWindowLongPtr(_overlayHwnd, Win32.GWL_EXSTYLE);
                Win32.SetWindowLongPtr(_overlayHwnd, Win32.GWL_EXSTYLE, ex | (nint)Win32.WS_EX_NOACTIVATE);
            }
            SyncOverlay("OverlayOpened");
        };
        _overlay.Show(this); // owned: stays above the owner, hides/minimizes with it
    }

    /// <summary>Put the overlay exactly over the video child window, in physical pixels (no DIP math).</summary>
    private void SyncOverlay(string reason)
    {
        if (_overlay is null || _overlayHwnd == 0 || _mainHwnd == 0) return;
        // The video fills the client area. Use the main window's client rect: it is current as soon
        // as WM_SIZE arrives, whereas the video child HWND is only resized later in Avalonia's layout pass
        // (reading it was why the overlay stayed at the old size after maximize/fullscreen).
        if (!Win32.GetClientRect(_mainHwnd, out var rc)) return;
        var origin = new Win32.POINT();
        Win32.ClientToScreen(_mainHwnd, ref origin);
        Win32.SetWindowPos(_overlayHwnd, 0, origin.X, origin.Y, rc.Right - rc.Left, rc.Bottom - rc.Top,
            Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
        _syncCount++;
        _overlay.SetSyncInfo($"sync #{_syncCount} ({reason}) {rc.Right}x{rc.Bottom} @ {origin.X},{origin.Y} scale {RenderScaling:0.##}");
    }

    public void ToggleFullscreen() =>
        WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;

    public void HandleKey(KeyEventArgs e, string source)
    {
        switch (e.Key)
        {
            case Key.Space: _mpv.Command("cycle", "pause"); break;
            case Key.F or Key.F11: ToggleFullscreen(); break;
            case Key.Escape when WindowState == WindowState.FullScreen: WindowState = WindowState.Normal; break;
            case Key.Left: _mpv.Command("seek", "-10", "relative"); break;
            case Key.Right: _mpv.Command("seek", "10", "relative"); break;
            default: return;
        }
        e.Handled = true;
        _overlay?.SetLastKey($"{e.Key} via {source} window");
    }

    protected override void OnClosed(EventArgs e)
    {
        _overlay?.Close();
        base.OnClosed(e);
    }
}

internal sealed class OverlayWindow : Window
{
    private readonly MainWindow _main;
    private readonly Button _play = new() { Content = "Play/Pause" };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, Width = 600 };
    private readonly TextBlock _time = new() { Foreground = Brushes.White, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private readonly TextBlock _info = new() { Foreground = Brushes.White, FontSize = 12 };
    private readonly TextBlock _key = new() { Foreground = Brushes.White, FontSize = 12 };
    private bool _dragging;

    public OverlayWindow(MainWindow main)
    {
        _main = main;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None; // Avalonia 12 name for SystemDecorations
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        ShowInTaskbar = false;
        ShowActivated = false; // Show(owner) otherwise activates the overlay at startup
        CanResize = false;
        // Nearly transparent rather than null, so clicks anywhere on the video land on the overlay.
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));

        _play.Click += (_, _) => _main.Player.Command("cycle", "pause");
        _seek.AddHandler(PointerPressedEvent, (_, _) => _dragging = true, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        _seek.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _dragging = false;
            _main.Player.Command("seek", _seek.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "absolute");
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);

        var bar = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(16),
            Children = { _play, _seek, _time },
        };
        var panel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            Child = bar,
        };
        var debug = new StackPanel { Margin = new Thickness(12), Children = { _info, _key } };
        Content = new Grid { Children = { debug, panel } };

        DoubleTapped += (_, _) => _main.ToggleFullscreen();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => UpdatePosition();
        timer.Start();
    }

    public void SetSyncInfo(string text) => _info.Text = text;
    public void SetLastKey(string text) => _key.Text = "last key: " + text;

    private void UpdatePosition()
    {
        var pos = _main.Player.GetDouble("time-pos");
        var dur = _main.Player.GetDouble("duration");
        if (dur is > 0)
        {
            _seek.Maximum = dur.Value;
            if (!_dragging && pos is not null) _seek.Value = pos.Value;
        }
        _time.Text = $"{Fmt(pos)} / {Fmt(dur)}  {(_main.Player.GetString("pause") == "yes" ? "paused" : "")}";
    }

    private static string Fmt(double? s) => s is null ? "--:--" : TimeSpan.FromSeconds(s.Value).ToString(@"h\:mm\:ss");
}
