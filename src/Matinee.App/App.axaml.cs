using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Matinee.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = AppServices.Create(AppEnvironment.ForCurrentUser());
            desktop.MainWindow = new MainWindow { DataContext = services.Root };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
