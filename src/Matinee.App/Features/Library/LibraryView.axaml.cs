using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Matinee.App.Features.Library;

public partial class LibraryView : UserControl
{
    private const double HorizontalMargins = 80;
    private LibraryViewModel? _vm;

    public LibraryView()
    {
        InitializeComponent();
        Scroller.SizeChanged += (_, e) =>
        {
            if (DataContext is LibraryViewModel vm) vm.OnViewportWidthChanged(e.NewSize.Width - HorizontalMargins);
        };
        Scroller.ScrollChanged += (_, _) =>
        {
            if (DataContext is LibraryViewModel vm) vm.ScrollOffset = Scroller.Offset.Y;
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.RestoreScroll -= OnRestoreScroll;
        _vm = DataContext as LibraryViewModel;
        if (_vm is not null) _vm.RestoreScroll += OnRestoreScroll;
    }

    /// <summary>After the reloaded rows have been laid out, so the extent is there to scroll into.</summary>
    private void OnRestoreScroll(double y) =>
        Dispatcher.UIThread.Post(() => Scroller.Offset = new Vector(Scroller.Offset.X, y), DispatcherPriority.Background);
}
