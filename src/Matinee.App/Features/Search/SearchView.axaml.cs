using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Matinee.App.Features.Search;

public partial class SearchView : UserControl
{
    public SearchView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        QueryBox.Focus();
    }
}
