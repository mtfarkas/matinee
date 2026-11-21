using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace LinuxVideoSpike;

/// <summary>
/// Usage: LinuxVideoSpike [--glx] [--drawn-decorations] [--no-x11-display] [--hwdec=MODE] [--header="Name: value"] URL-or-file
/// Default: EGL, Avalonia decides decorations (--drawn-decorations forces the experimental drawn ones), X11 display passed to mpv (for VA-API), hwdec=auto-safe.
/// </summary>
internal static class Program
{
    public static SpikeArgs Args { get; private set; } = new();

    // EnableDrawnDecorations is experimental in Avalonia 12.1.6 (AVALONIA_X11_CSD); only set when asked, so the default
    // run shows what Avalonia does on its own with an extended client area.
    private static X11PlatformOptions X11Options(SpikeArgs a)
    {
        var o = new X11PlatformOptions { RenderingMode = a.Glx ? [X11RenderingMode.Glx] : [X11RenderingMode.Egl] };
#pragma warning disable AVALONIA_X11_CSD
        if (a.DrawnDecorations) o.EnableDrawnDecorations = true;
#pragma warning restore AVALONIA_X11_CSD
        return o;
    }

    [STAThread]
    public static void Main(string[] args)
    {
        Args = SpikeArgs.Parse(args);
        Console.WriteLine($"[spike] {Args}");
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(X11Options(Args))
            .StartWithClassicDesktopLifetime(args);
    }
}

internal sealed record SpikeArgs
{
    public bool Glx { get; init; }
    public bool DrawnDecorations { get; init; }
    public bool PassX11Display { get; init; } = true;
    public string Hwdec { get; init; } = "auto-safe";
    public string? Header { get; init; }
    public string? Source { get; init; }

    public static SpikeArgs Parse(string[] args)
    {
        var a = new SpikeArgs();
        foreach (var arg in args)
        {
            if (arg == "--glx") a = a with { Glx = true };
            else if (arg == "--drawn-decorations") a = a with { DrawnDecorations = true };
            else if (arg == "--no-x11-display") a = a with { PassX11Display = false };
            else if (arg.StartsWith("--hwdec=")) a = a with { Hwdec = arg["--hwdec=".Length..] };
            else if (arg.StartsWith("--header=")) a = a with { Header = arg["--header=".Length..] };
            else if (!arg.StartsWith("--")) a = a with { Source = arg };
        }
        return a;
    }

    public override string ToString() =>
        $"gl={(Glx ? "glx" : "egl")} drawnDecorations={DrawnDecorations} x11Display={PassX11Display} hwdec={Hwdec} header={(Header is null ? "none" : "set")} source={(Source is null ? "none" : "set")}";
}

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
