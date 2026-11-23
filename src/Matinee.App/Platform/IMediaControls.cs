namespace Matinee.App.Platform;

/// <summary>A button of the system's media controls.</summary>
public enum MediaButton { Play, Pause, TogglePlayPause, Next, Previous, Stop }

/// <summary>What the system's media controls show while something plays.</summary>
/// <param name="Title">The big line: the episode or movie name.</param>
/// <param name="Subtitle">The line under it ("Show · S1 E2"), or null.</param>
/// <param name="Artwork">An encoded picture (JPEG, PNG…), or null while there's none.</param>
public sealed record NowPlaying(string Title, string? Subtitle, bool IsPaused, bool HasNext, byte[]? Artwork);

/// <summary>The operating system's media controls: on Windows the media flyout, the lock screen, headset buttons and the
/// taskbar thumbnail buttons. Called on the UI thread; <see cref="ButtonPressed"/> is raised on it.</summary>
public interface IMediaControls
{
    event Action<MediaButton>? ButtonPressed;

    /// <summary>Shows (or updates) what's playing.</summary>
    void Show(NowPlaying nowPlaying);

    /// <summary>Nothing plays any more: empty and hide the controls.</summary>
    void Clear();
}
