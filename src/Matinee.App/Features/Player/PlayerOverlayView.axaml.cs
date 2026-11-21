using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Matinee.App.Features.Player;

/// <summary>The player's controls, drawn in the overlay window above the video. Pointer movement over it shows the
/// controls; a double-click on the video area toggles fullscreen; a single click does nothing.</summary>
public partial class PlayerOverlayView : UserControl
{
    private static readonly Cursor Hidden = new(StandardCursorType.None);
    private PlayerViewModel? _vm;

    // The episode the episode menu was last built around, to tell a list refresh from a new episode.
    private string? _menuCurrentId;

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
        // The content only: the bars' faded strips cover much of a windowed video and must not hold the controls up.
        foreach (var bar in new Control[] { TitleArea, TopButtons, BottomContent })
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
        // After layout, so the rows exist and have their places.
        EpisodesFlyout.Opened += (_, _) => Dispatcher.UIThread.Post(ScrollToCurrentEpisode, DispatcherPriority.Loaded);
    }

    /// <summary>Scrolls the episode now playing near the top of the menu, with a little room above it (the scroll
    /// viewer clamps this at the end of the list). When the user collapsed its season, that season's header instead.</summary>
    private void ScrollToCurrentEpisode()
    {
        var all = EpisodesScroll.GetVisualDescendants().ToList();
        Visual? target = (Visual?)all.OfType<Button>().FirstOrDefault(b => b.DataContext is EpisodeEntry { IsCurrent: true })
            ?? all.OfType<Expander>().FirstOrDefault(x => x.DataContext is SeasonGroup g && g.Episodes.Any(e => e.IsCurrent));
        if (target is null || EpisodesScroll.Content is not Visual content || target.TranslatePoint(default, content) is not { } top) return;
        const double above = 24;
        EpisodesScroll.Offset = new Vector(0, Math.Max(0, top.Y - above));
    }

    /// <summary>The menu was rebuilt. While it's open, a new current episode (autoplay, Next) is scrolled to. A refreshed
    /// list for the same one stays put: the view model keeps its seasons as they were, so the scroll offset still fits.</summary>
    private void OnEpisodeMenuRebuilt()
    {
        var current = _vm?.EpisodeMenu.SelectMany(g => g.Episodes).FirstOrDefault(e => e.IsCurrent)?.Episode.Id;
        var newEpisode = current != _menuCurrentId;
        _menuCurrentId = current;
        if (newEpisode && EpisodesFlyout.IsOpen) Dispatcher.UIThread.Post(ScrollToCurrentEpisode, DispatcherPriority.Loaded);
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
            case nameof(PlayerViewModel.EpisodeMenu):
                OnEpisodeMenuRebuilt();
                break;
            case nameof(PlayerViewModel.IsMenuOpen) when _vm is { IsMenuOpen: false }:
                // Esc closes the menus through the view model.
                EpisodesFlyout.Hide();
                TracksFlyout.Hide();
                break;
            case nameof(PlayerViewModel.PreviewFraction) or nameof(PlayerViewModel.PreviewVisible):
                PlacePreview();
                break;
            case nameof(PlayerViewModel.ControlsVisible):
                // The cursor hides with the controls.
                RootGrid.Cursor = _vm is { ControlsVisible: false } ? Hidden : null;
                break;
        }
    }

    /// <summary>Centres the preview over the pointer's spot on the seek bar, kept within the bar, just above it.</summary>
    private void PlacePreview()
    {
        if (_vm is not { PreviewVisible: true } || SeekBarControl.TranslatePoint(default, RootGrid) is not { } barTopLeft) return;
        var width = PreviewBox.Width;
        var barWidth = SeekBarControl.Bounds.Width;
        var left = barTopLeft.X + Math.Clamp(_vm.PreviewFraction * barWidth - width / 2, 0, Math.Max(0, barWidth - width));
        var bottom = RootGrid.Bounds.Height - barTopLeft.Y + 8;
        PreviewBox.Margin = new Thickness(left, 0, 0, bottom);
    }

    private void OnEpisodeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: EpisodeEntry entry } || _vm is null) return;
        EpisodesFlyout.Hide();
        _vm.PlayEpisodeCommand.Execute(entry.Episode);
    }
}
