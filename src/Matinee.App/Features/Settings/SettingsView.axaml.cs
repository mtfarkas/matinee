using Avalonia.Controls;

namespace Matinee.App.Features.Settings;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        // Keyword fields apply when left (and on Enter, through their key bindings).
        IntroBox.LostFocus += (_, _) => (DataContext as SettingsViewModel)?.CommitKeywords();
        OutroBox.LostFocus += (_, _) => (DataContext as SettingsViewModel)?.CommitKeywords();
    }
}
