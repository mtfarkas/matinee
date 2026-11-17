using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Features.Library;
using Matinee.App.Features.Shell;
using Matinee.Core;

namespace Matinee.App.Tests;

public sealed class LibraryViewTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    private static MediaItem Item(int i) => new($"m{i}", $"Movie {i}", MediaItemKind.Movie, null, null, null, null, null, null, false);

    [AvaloniaFact]
    public async Task GridRealizesOnlyVisibleRows()
    {
        _f.Server.LibraryPage = (_, start, count) =>
            new PagedResult<MediaItem>(Enumerable.Range(start, Math.Min(count, 1000 - start)).Select(Item).ToList(), 1000);
        var vm = new LibraryViewModel(new MediaLibrary("lib-movies", "Movies", LibraryKind.Movies), _f.Context, new ShellViewModel(_f.Context));
        await vm.OnNavigatedToAsync(CancellationToken.None);

        var view = new LibraryView { DataContext = vm };
        var window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1000, vm.Items.Count);
        Assert.True(vm.Rows.Count > 100);
        var realized = view.GetVisualDescendants().OfType<GridRowView>().ToList();
        Assert.InRange(realized.Count, 1, 11);

        view.GetVisualDescendants().OfType<ScrollViewer>().First().ScrollToEnd();
        Dispatcher.UIThread.RunJobs();

        var last = vm.Rows[^1];
        Assert.Contains(view.GetVisualDescendants().OfType<GridRowView>(), r => r.DataContext == last);
        Assert.InRange(view.GetVisualDescendants().OfType<GridRowView>().Count(), 1, 11);
    }
}
