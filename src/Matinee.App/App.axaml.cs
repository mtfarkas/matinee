using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Matinee.App.Diagnostics;
using Matinee.App.Navigation;

namespace Matinee.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = AppServices.Create(AppEnvironment.ForCurrentUser());
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                services.HandleUnhandled(e.Exception);
                e.Handled = true;
            };
            var window = new MainWindow { DataContext = services.Root };
            desktop.MainWindow = window;
            StartupTrace.HomeInteractive += () =>
            {
                StartupTrace.WriteIfEnabled(services.Environment.DataDirectory);
                if (StartupTrace.PerfProbeRequested) _ = new PerfProbe(services, window).RunAsync();
            };
            window.Opened += (_, _) =>
            {
                StartupTrace.Mark("window-shown");
                window.RequestAnimationFrame(_ => StartupTrace.Mark("first-frame"));
                // No saved session: Home never comes, so the probe reports that and closes.
                if (StartupTrace.PerfProbeRequested && services.Root.Screen != RootScreen.Shell)
                    _ = new PerfProbe(services, window).RunAsync();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
