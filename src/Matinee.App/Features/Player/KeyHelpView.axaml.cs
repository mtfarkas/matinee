using Avalonia.Controls;
using Avalonia.Input;

namespace Matinee.App.Features.Player;

/// <summary>The key help over the video (issue #36). A click anywhere on it closes it; the scroll wheel scrolls it.</summary>
public partial class KeyHelpView : UserControl
{
    public KeyHelpView()
    {
        InitializeComponent();
        PointerPressed += (_, e) =>
        {
            if (DataContext is PlayerViewModel { IsKeyHelpOpen: true } player) player.IsKeyHelpOpen = false;
            e.Handled = true;
        };
    }
}
