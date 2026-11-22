using Avalonia;
using Matinee.App.Diagnostics;

namespace Matinee.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        StartupTrace.Mark("main");
        StartupTrace.PerfProbeRequested = args.Contains("--perf-probe");
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>On Linux (X11/XWayland), EGL first: VA-API hardware decoding through mpv's render API needs it. Software
    /// last, so the app still runs without OpenGL (video then reports itself unavailable).</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect()
        .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Egl, X11RenderingMode.Glx, X11RenderingMode.Software] });
}
