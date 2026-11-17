using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Matinee.App.Features.Login;

public partial class LoginView : UserControl
{
    public LoginView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ServerBox.Focus();
    }
}
