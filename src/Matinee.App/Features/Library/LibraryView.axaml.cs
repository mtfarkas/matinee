using Avalonia.Controls;

namespace Matinee.App.Features.Library;

public partial class LibraryView : UserControl
{
    private const double HorizontalMargins = 80;

    public LibraryView()
    {
        InitializeComponent();
        Scroller.SizeChanged += (_, e) =>
        {
            if (DataContext is LibraryViewModel vm) vm.OnViewportWidthChanged(e.NewSize.Width - HorizontalMargins);
        };
    }
}
