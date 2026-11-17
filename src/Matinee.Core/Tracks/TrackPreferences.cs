namespace Matinee.Core.Tracks;

public static class TrackPreferences
{
    /// <summary>What to remember for a series after the user picks tracks (details page, or mid-playback in plan 3).
    /// Stored by language, never by index. A null audio pick keeps the previous audio language; no subtitle means
    /// Off but keeps the previous subtitle language, so turning subtitles back on finds the same language.</summary>
    public static TrackPreference FromPick(AudioTrack? audio, SubtitleTrack? subtitle, TrackPreference? previous)
    {
        var audioLanguage = audio is null ? previous?.AudioLanguage : Known(audio.Language);
        return subtitle switch
        {
            null => new TrackPreference(audioLanguage, SubtitleMode.Off, previous?.SubtitleLanguage),
            { IsForced: true } => new TrackPreference(audioLanguage, SubtitleMode.ForcedOnly, Known(subtitle.Language)),
            _ => new TrackPreference(audioLanguage, SubtitleMode.Full, Known(subtitle.Language)),
        };
    }

    private static string? Known(string language)
    {
        var normalized = LanguageCodes.Normalize(language);
        return normalized == LanguageCodes.Undetermined ? null : normalized;
    }
}
