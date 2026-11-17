namespace Matinee.Core;

/// <summary>An audio stream. <see cref="Language"/> is already normalized (see <see cref="LanguageCodes"/>).
/// <see cref="Index"/> is the server's stream index (Jellyfin <c>MediaStream.Index</c>).</summary>
public sealed record AudioTrack(int Index, string Language, string? Title, bool IsDefault);

/// <summary>A subtitle stream. <see cref="Language"/> is already normalized.</summary>
public sealed record SubtitleTrack(
    int Index,
    string Language,
    string? Title,
    bool IsDefault,
    bool IsForced,
    bool IsExternal,
    Uri? ExternalUri);

public enum SubtitleMode { Off, ForcedOnly, Full }

public sealed record TrackPreference(string? AudioLanguage, SubtitleMode SubtitleMode, string? SubtitleLanguage);

public sealed record TrackSelection(int? AudioIndex, int? SubtitleIndex);
