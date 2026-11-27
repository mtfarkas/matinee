using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Matinee.App.Diagnostics;
using Matinee.App.Navigation;

namespace Matinee.App;

public partial class App : Application
{
    /// <summary>Held while Matinee runs, so the uninstaller can ask for it to be closed first (Matinee.iss's <c>InitializeUninstall</c>).</summary>
    public const string RunningMutexName = "Matinee.Running";

    private static Mutex? _running;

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
            if (OperatingSystem.IsWindows())
            {
                WatchTheSession(desktop, window, services);
                // Held until the process ends: the uninstaller refuses while it exists (see Matinee.iss).
                _running = new Mutex(false, RunningMutexName);
            }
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

    /// <summary>
    /// Setup's close request (Restart Manager, on every top-level window: the main window and the player overlay, which
    /// is a top-level window of its own) flushes settings and closes the app; on exit, the update downloaded this run is
    /// installed unless setup asked for the close or Windows is ending the session. Avalonia also answers a session end
    /// itself (its own window raises <c>ShutdownRequested</c>, then it shuts down), possibly before any of ours has seen
    /// the message: an OS-started request, or a main-window close for the operating system, counts as the session
    /// ending too (see <see cref="Platform.Windows.SessionWatcher.OnShutdownRequested"/> and
    /// <see cref="Platform.Windows.SessionWatcher.OnWindowClosing"/>).
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void WatchTheSession(IClassicDesktopStyleApplicationLifetime desktop, MainWindow window, AppServices services)
    {
        var watcher = new Platform.Windows.SessionWatcher();
        // Every window, as it opens: the main window (not shown yet) and each player overlay.
        Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler(typeof(Avalonia.Controls.Window), (sender, _) =>
        {
            if (sender is Avalonia.Controls.Window window && OperatingSystem.IsWindows()) watcher.Attach(window);
        });
        watcher.SetupWantsClose += () => services.CloseForSetupAsync().Forget();
        window.Closing += (_, e) => watcher.OnWindowClosing(e.CloseReason);
        desktop.ShutdownRequested += (_, _) =>
        {
            if (OperatingSystem.IsWindows()) watcher.OnShutdownRequested(Platform.Windows.SessionWatcher.IsSystemShuttingDown());
        };
        desktop.Exit += (_, _) => services.OnExit(watcher.SessionEnding, watcher.ClosingForSetup);
    }
}
