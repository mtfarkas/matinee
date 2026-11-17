namespace Matinee.Core.Settings;

/// <summary>User settings. Members are init properties with defaults, so a file written by an older version
/// (or missing members) still loads with sensible values. Plan 4 adds the remaining settings.</summary>
public sealed record AppSettings
{
    public static AppSettings Default { get; } = new();

    /// <summary>The global fallback for track selection: no preferred audio (use the file's default), subtitles off.</summary>
    public TrackPreference DefaultTracks { get; init; } = new(null, SubtitleMode.Off, null);
}
