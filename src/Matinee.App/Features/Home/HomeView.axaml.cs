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
        if (DataContext is HomeViewModel { CurrentLoad: { } load } home) MarkWhenLoadedAsync(home, load).Forget();
    }

    /// <summary>A page load never throws (its failure becomes <see cref="Navigation.PageViewModel.ErrorMessage"/>), so a
    /// failed Home is told apart by its error, and one closed mid-load by IsClosed: neither is marked.</summary>
    private async Task MarkWhenLoadedAsync(HomeViewModel home, Task load)
    {
        await load;
        if (home.ErrorMessage is not null || home.IsClosed) return; // failed, or left (closed) before it loaded
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => StartupTrace.MarkHomeInteractive());
    }
}
