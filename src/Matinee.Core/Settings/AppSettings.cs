namespace Matinee.Core.Settings;

/// <summary>User settings, immutable. <see cref="SettingsStore"/> fills members missing from the file with these defaults
/// (an older version, a hand edit). Plan 4 adds the remaining settings and their page.</summary>
public sealed record AppSettings
{
    public static AppSettings Default { get; } = new();

    /// <summary>The global fallback for track selection: no preferred audio (use the file's default), subtitles off.</summary>
    public TrackPreference DefaultTracks { get; init; } = new(null, SubtitleMode.Off, null);

    /// <summary>How far the arrow keys and the seek buttons jump.</summary>
    public int SeekStepSeconds { get; init; } = 10;

    /// <summary>At the end of an episode, play the next one after a countdown.</summary>
    public bool AutoplayNext { get; init; } = true;

    /// <summary>mpv <c>hwdec</c>: <c>auto-safe</c> when on, <c>no</c> when off.</summary>
    public bool HardwareDecoding { get; init; } = true;

    /// <summary>mpv <c>sub-scale</c>.</summary>
    public double SubtitleScale { get; init; } = 1.0;

    /// <summary>mpv <c>demuxer-max-bytes</c>, in MiB: the forward network cache.</summary>
    public int CacheMiB { get; init; } = 300;

    /// <summary>The player's volume (0–100), kept from the last playback.</summary>
    public int Volume { get; init; } = 100;
}
