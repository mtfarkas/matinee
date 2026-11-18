using Avalonia.Controls;
using Avalonia.Input;
using Matinee.App.Navigation;

namespace Matinee.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Tunnel so back works even when a focused control would handle the key or button itself.
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private RootViewModel? Root => DataContext as RootViewModel;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var back = e.Key == Key.Escape || (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Alt);
        if (back && Root?.TryGoBack() == true) e.Handled = true;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed && Root?.TryGoBack() == true) e.Handled = true;
    }
}
