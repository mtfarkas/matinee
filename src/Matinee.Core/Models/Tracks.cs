namespace Matinee.Core;

/// <summary>An audio stream. <see cref="Language"/> is already normalized (see <see cref="LanguageCodes"/>).
/// <see cref="Index"/> is the server's stream index (Jellyfin <c>MediaStream.Index</c>).</summary>
public sealed record AudioTrack(int Index, string Language, string? Title, bool IsDefault);

/// <summary>A subtitle stream. <see cref="Language"/> is already normalized. <see cref="Title"/> is the label shown to
/// the user; <see cref="StreamTitle"/> is the raw title tag from the file (e.g. "Basic Subtitles [iKaos]"), stable across
/// episodes, and is what track memory matches on.</summary>
public sealed record SubtitleTrack(
    int Index,
    string Language,
    string? Title,
    bool IsDefault,
    bool IsForced,
    bool IsExternal,
    Uri? ExternalUri,
    string? StreamTitle = null);

public enum SubtitleMode { Off, ForcedOnly, Full }

/// <summary>What to pick for a series: by language and subtitle mode, never by index. <see cref="SubtitleTitle"/> breaks
/// ties between subtitle tracks (e.g. several full English fansubs) and can find a track with no language tag.</summary>
public sealed record TrackPreference(string? AudioLanguage, SubtitleMode SubtitleMode, string? SubtitleLanguage, string? SubtitleTitle = null);

public sealed record TrackSelection(int? AudioIndex, int? SubtitleIndex);
