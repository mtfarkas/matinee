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

        // The title bar's empty area moves the window; double-click toggles maximize. (Where the platform already
        // treats it as a caption, these events simply don't arrive.)
        TitleBar.PointerPressed += (_, e) =>
        {
            if (e.Source == TitleBar && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        TitleBar.DoubleTapped += (_, e) =>
        {
            if (e.Source != TitleBar) return;
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        };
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
