using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace LinuxVideoSpike;

public partial class MainWindow : Window
{
    private static readonly Cursor HiddenCursor = new(StandardCursorType.None);
    private readonly Mpv _mpv = new();
    private readonly VideoControl _video;
    private readonly DispatcherTimer _tick;
    private DateTime _lastPointerMove = DateTime.UtcNow;
    private bool _seeking;
    private int _lastFrames;
    private int _ticks;
    private DateTime _lastTick = DateTime.UtcNow;
    private WindowState _beforeFullscreen = WindowState.Normal;

    public MainWindow()
    {
        InitializeComponent();
        var args = Program.Args;

        _mpv.SetOption("vo", "libmpv");
        _mpv.SetOption("hwdec", args.Hwdec);
        _mpv.SetOption("keep-open", "yes");
        _mpv.SetOption("osc", "no");
        _mpv.SetOption("input-default-bindings", "no");
        _mpv.SetOption("cache", "yes");
        _mpv.SetOption("demuxer-max-bytes", "300MiB");
        _mpv.SetOption("terminal", "yes");
        _mpv.SetOption("msg-level", "all=info");
        _mpv.Initialize();
        if (args.Header is { } header) _mpv.Command("change-list", "http-header-fields", "append", header);

        _video = new VideoControl(_mpv, args.PassX11Display);
        _video.Ready += _ => Dispatcher.UIThread.Post(() =>
        {
            if (args.Source is { } source) _mpv.Command("loadfile", source);
            else Caption.Text = "No source given: pass a URL or file path";
        });
        Stage.Children.Insert(0, _video);

        Btn("PlayPause").Click += (_, _) => TogglePause();
        Btn("Fullscreen").Click += (_, _) => ToggleFullscreen();
        Btn("Pin").Click += (_, _) =>
        {
            Topmost = !Topmost;
            Btn("Pin").Content = $"Pin on top: {(Topmost ? "on" : "off")}";
        };
        Btn("MoveWindow").Click += (_, _) =>
        {
            WindowState = WindowState.Normal;
            Position = new PixelPoint(100, 100);
        };

        var seek = this.FindControl<Slider>("Seek")!;
        seek.AddHandler(PointerPressedEvent, (_, _) => _seeking = true, RoutingStrategies.Tunnel);
        seek.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _seeking = false;
            _mpv.Command("seek", seek.Value.ToString(CultureInfo.InvariantCulture), "absolute");
        }, RoutingStrategies.Tunnel);

        _video.DoubleTapped += (_, _) => ToggleFullscreen();
        AddHandler(PointerMovedEvent, (_, _) => _lastPointerMove = DateTime.UtcNow, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Tick());
        _tick.Start();
        Closing += (_, _) => _tick.Stop();
        Closed += (_, _) => _mpv.Dispose();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Space: TogglePause(); break;
            case Key.F11: ToggleFullscreen(); break;
            case Key.Escape when WindowState == WindowState.FullScreen: ToggleFullscreen(); break;
            case Key.Right: _mpv.Command("seek", "10"); break;
            case Key.Left: _mpv.Command("seek", "-10"); break;
            default: return;
        }
        e.Handled = true;
    }

    private void TogglePause()
    {
        _mpv.Command("cycle", "pause");
        Btn("PlayPause").Content = _mpv.GetString("pause") == "yes" ? "Play" : "Pause";
    }

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _beforeFullscreen;
            this.FindControl<Grid>("TitleBar")!.IsVisible = true;
        }
        else
        {
            _beforeFullscreen = WindowState;
            WindowState = WindowState.FullScreen;
            this.FindControl<Grid>("TitleBar")!.IsVisible = false;
        }
    }

    private void Tick()
    {
        var idle = DateTime.UtcNow - _lastPointerMove > TimeSpan.FromSeconds(3);
        this.FindControl<Border>("Controls")!.IsVisible = !idle;
        _video.Cursor = idle ? HiddenCursor : null;

        var pos = _mpv.GetDouble("time-pos") ?? 0;
        var dur = _mpv.GetDouble("duration") ?? 0;
        var seek = this.FindControl<Slider>("Seek")!;
        if (!_seeking)
        {
            seek.Maximum = Math.Max(1, dur);
            seek.Value = pos;
        }
        this.FindControl<TextBlock>("Time")!.Text = $"{TimeSpan.FromSeconds(pos):h\\:mm\\:ss} / {TimeSpan.FromSeconds(dur):h\\:mm\\:ss}";

        var now = DateTime.UtcNow;
        var fps = (_video.Frames - _lastFrames) / (now - _lastTick).TotalSeconds;
        _lastFrames = _video.Frames;
        _lastTick = now;
        Info.Text =
            $"GL: {_video.GlInfo}\n" +
            $"args: {Program.Args}\n" +
            $"hwdec-current={_mpv.GetString("hwdec-current")}  video={_mpv.GetString("width")}x{_mpv.GetString("height")} " +
            $"codec={_mpv.GetString("video-codec")}  container-fps={_mpv.GetString("container-fps")}  rendered-fps={fps:F1}  " +
            $"drops(vo)={_mpv.GetString("frame-drop-count")}  drops(dec)={_mpv.GetString("decoder-frame-drop-count")}\n" +
            $"window: state={WindowState} pos={Position} client={ClientSize} scaling={RenderScaling:F2} topmost={Topmost}";
        if (++_ticks % 8 == 0) Console.WriteLine($"[spike] {Info.Text!.Replace('\n', ' ')}");
    }

    private Button Btn(string name) => this.FindControl<Button>(name)!;
}
