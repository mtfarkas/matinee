using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Matinee.App.Features.Player;

/// <summary>The player's controls, drawn in the overlay window above the video. Pointer movement over it shows the
/// controls; a double-click on the video area toggles fullscreen; a single click does nothing.</summary>
public partial class PlayerOverlayView : UserControl
{
    private static readonly Cursor Hidden = new(StandardCursorType.None);
    private PlayerViewModel? _vm;

    private Flyout EpisodesFlyout => (Flyout)EpisodesButton.Flyout!;
    private Flyout TracksFlyout => (Flyout)TracksButton.Flyout!;

    public PlayerOverlayView()
    {
        InitializeComponent();
        PointerMoved += (_, _) => _vm?.OnPointerMoved();
        VideoArea.DoubleTapped += (_, e) =>
        {
            _vm?.ToggleFullscreenCommand.Execute(null);
            e.Handled = true;
        };
        foreach (var bar in new Control[] { TopBar, BottomBar })
        {
            bar.PointerEntered += (_, _) => SetOverControls(true);
            bar.PointerExited += (_, _) => SetOverControls(false);
        }
        foreach (var flyout in new[] { EpisodesFlyout, TracksFlyout })
        {
            flyout.Opening += (_, _) =>
            {
                if (flyout.Content is Control content) content.DataContext = _vm;
            };
            flyout.Opened += (_, _) => SetMenuOpen(true);
            flyout.Closed += (_, _) => SetMenuOpen(false);
        }
    }

    private void SetOverControls(bool value)
    {
        if (_vm is not null) _vm.IsPointerOverControls = value;
    }

    private void SetMenuOpen(bool value)
    {
        if (_vm is not null) _vm.IsMenuOpen = value;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        _vm = DataContext as PlayerViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerViewModel.IsMenuOpen) when _vm is { IsMenuOpen: false }:
                // Esc closes the menus through the view model.
                EpisodesFlyout.Hide();
                TracksFlyout.Hide();
                break;
            case nameof(PlayerViewModel.ControlsVisible):
                // The cursor hides with the controls.
                RootGrid.Cursor = _vm is { ControlsVisible: false } ? Hidden : null;
                break;
        }
    }

    private void OnEpisodeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: EpisodeEntry entry } || _vm is null) return;
        EpisodesFlyout.Hide();
        _vm.PlayEpisodeCommand.Execute(entry.Episode);
    }
}
