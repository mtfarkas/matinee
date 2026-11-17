using Avalonia.Controls;

namespace Matinee.App.Features.Series;

public partial class SeriesView : UserControl
{
    public SeriesView()
    {
        InitializeComponent();
        // Overview is 4 lines until "More" expands it.
        MoreButton.Click += (_, _) =>
        {
            Overview.MaxLines = 0;
            MoreButton.IsVisible = false;
        };
    }
}
