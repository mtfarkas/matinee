using Avalonia.Controls;
using Avalonia.Interactivity;
using Matinee.App.Diagnostics;

namespace Matinee.App.Features.Home;

public partial class HomeView : UserControl
{
    public HomeView() => InitializeComponent();

    /// <summary>The cold-start finish line: Home's rows loaded and the next frame drawn with them.</summary>
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is HomeViewModel { CurrentLoad: { } load }) MarkWhenLoadedAsync(load).Forget();
    }

    private async Task MarkWhenLoadedAsync(Task load)
    {
        try
        {
            await load;
        }
        catch (Exception)
        {
            // The page shows its own error; the trace just isn't marked.
            return;
        }
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => StartupTrace.MarkHomeInteractive());
    }
}
