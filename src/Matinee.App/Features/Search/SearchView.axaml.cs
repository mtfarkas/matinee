using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Matinee.App.Features.Search;

public partial class SearchView : UserControl
{
    private SearchViewModel? _vm;

    public SearchView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        QueryBox.Focus();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.FocusRequested -= FocusBox;
        _vm = DataContext as SearchViewModel;
        if (_vm is not null) _vm.FocusRequested += FocusBox;
    }

    private void FocusBox()
    {
        QueryBox.Focus();
        QueryBox.SelectAll();
    }
}
