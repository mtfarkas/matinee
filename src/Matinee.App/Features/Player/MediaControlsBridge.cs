using System.ComponentModel;
using Matinee.App.Diagnostics;
using Matinee.App.Formatting;
using Matinee.App.Platform;
using Matinee.Core;

namespace Matinee.App.Features.Player;

/// <summary>
/// Keeps the system's media controls in step with one player: shown once the first file has loaded (a failed start
/// never shows), updated on pause, episode switches and the next episode's availability, cleared when the player
/// closes. Their buttons become player commands. The artwork loads in the background; the text doesn't wait for it,
/// and a picture that arrives after the item changed is dropped. Lives as long as the player (its events hold it).
/// </summary>
public sealed class MediaControlsBridge
{
    /// <summary>Wide enough for the flyout and the lock screen at 200 %.</summary>
    public const int ArtworkWidth = 480;

    private readonly PlayerViewModel _player;
    private readonly IMediaControls _controls;
    private readonly Func<ImageRef, CancellationToken, Task<byte[]?>>? _loadArtwork;
    private bool _shown;
    private bool _detached;
    private ImageRef? _artworkImage;
    private byte[]? _artwork;
    private CancellationTokenSource? _artworkLoad;

    private MediaControlsBridge(PlayerViewModel player, IMediaControls controls,
        Func<ImageRef, CancellationToken, Task<byte[]?>>? loadArtwork)
    {
        _player = player;
        _controls = controls;
        _loadArtwork = loadArtwork;
    }

    /// <param name="loadArtwork">Encoded image bytes for an image at <see cref="ArtworkWidth"/>, or null.</param>
    public static void Attach(PlayerViewModel player, IMediaControls controls,
        Func<ImageRef, CancellationToken, Task<byte[]?>>? loadArtwork)
    {
        var bridge = new MediaControlsBridge(player, controls, loadArtwork);
        player.PropertyChanged += bridge.OnPlayerChanged;
        player.Closed += bridge.Detach;
        controls.ButtonPressed += bridge.OnButton;
        bridge.Refresh();
    }

    /// <summary>Episode: the name, under it the show and code. Movie: the name alone.</summary>
    internal static (string Title, string? Subtitle) TextFor(MediaItem item)
    {
        if (item.Kind != MediaItemKind.Episode) return (item.Name, null);
        var showAndCode = Labels.SeriesAndCode(item);
        return (item.Name, showAndCode.Length == 0 ? null : showAndCode);
    }

    /// <summary>The landscape picture (an episode's still) suits a video; the poster otherwise.</summary>
    internal static ImageRef? ArtworkFor(MediaItem item) => item.Landscape ?? item.Poster;

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerViewModel.IsLoading) or nameof(PlayerViewModel.IsPaused)
            or nameof(PlayerViewModel.HasNextEpisode) or nameof(PlayerViewModel.CurrentItem))
            Refresh();
    }

    private void Refresh()
    {
        if (_detached || (!_shown && _player.IsLoading)) return;
        _shown = true;
        var item = _player.CurrentItem;
        var image = ArtworkFor(item);
        if (image != _artworkImage) StartArtwork(image);
        var (title, subtitle) = TextFor(item);
        _controls.Show(new NowPlaying(title, subtitle, _player.IsPaused, _player.HasNextEpisode, _artwork));
    }

    private void StartArtwork(ImageRef? image)
    {
        _artworkLoad?.Cancel();
        _artworkLoad = null;
        _artworkImage = image;
        _artwork = null;
        if (image is null || _loadArtwork is null) return;
        var load = _artworkLoad = new CancellationTokenSource();
        LoadArtworkAsync(image, load).Forget();
    }

    private async Task LoadArtworkAsync(ImageRef image, CancellationTokenSource load)
    {
        byte[]? bytes;
        try
        {
            bytes = await _loadArtwork!(image, load.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException
                                      or HttpRequestException)
        {
            return; // no picture; the text stays
        }
        if (_detached || load != _artworkLoad || bytes is null) return;
        _artwork = bytes;
        Refresh();
    }

    private void OnButton(MediaButton button) => _player.HandleMediaCommand(button switch
    {
        MediaButton.Play => PlayerCommand.Play,
        MediaButton.Pause => PlayerCommand.Pause,
        MediaButton.TogglePlayPause => PlayerCommand.TogglePause,
        MediaButton.Next => PlayerCommand.NextEpisode,
        MediaButton.Previous => PlayerCommand.Restart,
        MediaButton.Stop => PlayerCommand.Stop,
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, null),
    });

    private void Detach()
    {
        if (_detached) return;
        _detached = true;
        _player.PropertyChanged -= OnPlayerChanged;
        _player.Closed -= Detach;
        _controls.ButtonPressed -= OnButton;
        _artworkLoad?.Cancel();
        if (_shown) _controls.Clear();
    }
}
