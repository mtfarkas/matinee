namespace Matinee.Core.Tracks;

/// <summary>
/// Picks audio and subtitle tracks: the series' remembered preference first, then the global defaults,
/// then (audio only) the file's default track. Matching is by normalized language, never by index.
/// </summary>
public static class TrackSelector
{
    public static TrackSelection Select(
        IReadOnlyList<AudioTrack> audio,
        IReadOnlyList<SubtitleTrack> subs,
        TrackPreference? remembered,
        TrackPreference defaults)
    {
        var audioLanguages = Languages(remembered?.AudioLanguage, defaults.AudioLanguage);
        var subtitleLanguages = Languages(remembered?.SubtitleLanguage, defaults.SubtitleLanguage);
        var mode = remembered?.SubtitleMode ?? defaults.SubtitleMode;
        return new TrackSelection(SelectAudio(audio, audioLanguages), SelectSubtitle(subs, mode, subtitleLanguages));
    }

    private static int? SelectAudio(IReadOnlyList<AudioTrack> audio, IEnumerable<string> languages)
    {
        if (audio.Count == 0) return null;
        foreach (var language in languages)
        {
            var match = audio.FirstOrDefault(t => t.Language == language);
            if (match is not null) return match.Index;
        }
        return (audio.FirstOrDefault(t => t.IsDefault) ?? audio[0]).Index;
    }

    private static int? SelectSubtitle(IReadOnlyList<SubtitleTrack> subs, SubtitleMode mode, IEnumerable<string> languages)
    {
        if (mode == SubtitleMode.Off) return null;
        foreach (var language in languages)
        {
            var inLanguage = subs.Where(t => t.Language == language).ToList();
            var match = mode == SubtitleMode.ForcedOnly
                ? inLanguage.FirstOrDefault(t => t.IsForced)
                : inLanguage.FirstOrDefault(t => !t.IsForced) ?? inLanguage.FirstOrDefault(t => t.IsForced);
            if (match is not null) return match.Index;
        }
        return null; // the file's default subtitle is never auto-selected
    }

    /// <summary>Preference languages in fallback order, normalized. A missing preference is skipped, never "und".</summary>
    private static IEnumerable<string> Languages(params string?[] preferences) =>
        preferences
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(LanguageCodes.Normalize)
            .Where(l => l != LanguageCodes.Undetermined)
            .Distinct();
}
