using System.Text.RegularExpressions;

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
        return new TrackSelection(
            SelectAudio(audio, audioLanguages),
            SelectSubtitle(subs, mode, subtitleLanguages, remembered?.SubtitleTitle));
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

    private static int? SelectSubtitle(IReadOnlyList<SubtitleTrack> subs, SubtitleMode mode, IEnumerable<string> languages, string? title)
    {
        if (mode == SubtitleMode.Off) return null;
        var languageList = languages.ToList();

        // The remembered track by title: first within the preferred languages, then among tracks with no language
        // tag. An exact title wins; otherwise the title without its bracketed credits (fansub credits change per
        // episode: "English Dubtitles [Hikari/Mario2109]" vs "[Hikari/Ghosty64]"; "Basic Subtitles [iKaos]" vs
        // "Basic subtitles").
        if (!string.IsNullOrWhiteSpace(title))
        {
            var eligible = mode == SubtitleMode.ForcedOnly ? subs.Where(t => t.IsForced).ToList() : subs.ToList();
            var looseTitle = WithoutCredits(title);
            var searchLanguages = languageList.Append(LanguageCodes.Undetermined).ToList();
            foreach (var matches in new Func<SubtitleTrack, bool>[]
                     {
                         t => string.Equals(TitleOf(t)?.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase),
                         t => looseTitle.Length > 0 && WithoutCredits(TitleOf(t)) == looseTitle,
                     })
            {
                foreach (var language in searchLanguages)
                {
                    var named = eligible.FirstOrDefault(t => t.Language == language && matches(t));
                    if (named is not null) return named.Index;
                }
            }
        }

        foreach (var language in languageList)
        {
            var inLanguage = subs.Where(t => t.Language == language).ToList();
            var match = mode == SubtitleMode.ForcedOnly
                ? inLanguage.FirstOrDefault(t => t.IsForced)
                : inLanguage.FirstOrDefault(t => !t.IsForced) ?? inLanguage.FirstOrDefault(t => t.IsForced);
            if (match is not null) return match.Index;
        }
        return null; // the file's default subtitle is never auto-selected
    }

    private static string? TitleOf(SubtitleTrack track) => track.StreamTitle ?? track.Title;

    /// <summary>"English Dubtitles [Hikari/Mario2109]" → "english dubtitles": bracketed parts removed, spaces
    /// collapsed, lower case. Empty when the title is nothing but credits.</summary>
    private static string WithoutCredits(string? title) =>
        string.IsNullOrWhiteSpace(title)
            ? ""
            : string.Join(' ', Regex.Replace(title, @"\[[^\]]*\]|\([^)]*\)|\{[^}]*\}", " ")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>Preference languages in fallback order, normalized. A missing preference is skipped, never "und".</summary>
    private static IEnumerable<string> Languages(params string?[] preferences) =>
        preferences
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(LanguageCodes.Normalize)
            .Where(l => l != LanguageCodes.Undetermined)
            .Distinct();
}
