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
            // Process-wide, so set here for the real app only: tests build many AppServices side by side.
            Images.RemoteImage.Loader = services.ImageLoader;
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                services.HandleUnhandled(e.Exception);
                e.Handled = true;
            };
            // Faults of fire-and-forget work, and (the backstop) of any task nobody observed, take the same path.
            Diagnostics.TaskExtensions.FaultReporter = error => Dispatcher.UIThread.Post(() => services.HandleUnhandled(error));
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                Diagnostics.TaskExtensions.Report(e.Exception);
                e.SetObserved();
            };
            var window = new MainWindow { DataContext = services.Root, UiState = services.UiState };
            desktop.MainWindow = window;
            if (OperatingSystem.IsWindows())
            {
                var mediaControls = new Platform.Windows.WindowsMediaControls(window, services.Log.Write);
                services.MediaControls = mediaControls;
                window.Closed += (_, _) =>
                {
                    if (OperatingSystem.IsWindows()) mediaControls.Dispose();
                };
            }
            services.Exit = () => desktop.Shutdown();
            StartupTrace.HomeInteractive += () => StartupTrace.WriteIfEnabled(services.Environment.DataDirectory);
            window.Opened += (_, _) =>
            {
                StartupTrace.Mark("window-shown");
                services.StartUpdates();
                window.RequestAnimationFrame(_ => StartupTrace.Mark("first-frame"));
                // Started once: it waits for Home (or reports that there's no session, or that Home never loaded).
                if (StartupTrace.PerfProbeRequested) new PerfProbe(services, window).StartAsync(TimeSpan.FromSeconds(60)).Forget();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
