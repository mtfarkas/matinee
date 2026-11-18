namespace Matinee.Core.Segments;

/// <summary>Chapter-name keywords (lowercase) that mark intro and outro chapters.</summary>
public sealed record ChapterKeywords(IReadOnlyList<string> Intro, IReadOnlyList<string> Outro)
{
    public static ChapterKeywords Default { get; } = new(
        ["intro", "opening", "op"],
        ["outro", "ending", "ed", "credits", "end credits"]);

    /// <summary>Trimmed, lowercased, no empty entries, no duplicates. An empty list stays empty: "none".</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string?> entries) =>
        entries.Select(e => e?.Trim().ToLowerInvariant() ?? "").Where(e => e.Length > 0).Distinct().ToList();
}

/// <summary>
/// Resolves skippable intro/outro segments: the server's media segments when any are valid,
/// otherwise chapters whose names match the keywords.
/// </summary>
public static class SegmentDetector
{
    private static readonly TimeSpan MinimumLength = TimeSpan.FromSeconds(1);

    public static IReadOnlyList<SkipSegment> Resolve(
        IReadOnlyList<SkipSegment> serverSegments,
        IReadOnlyList<Chapter> chapters,
        TimeSpan duration,
        ChapterKeywords keywords)
    {
        var fromServer = Clean(serverSegments, duration);
        return fromServer.Count > 0 ? fromServer : Clean(FromChapters(chapters, duration, keywords), duration);
    }

    private static List<SkipSegment> FromChapters(IReadOnlyList<Chapter> chapters, TimeSpan duration, ChapterKeywords keywords)
    {
        var ordered = chapters.OrderBy(c => c.Start).ToList();
        var segments = new List<SkipSegment>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var kind = Classify(ordered[i].Name, keywords);
            if (kind is null) continue;
            var end = i + 1 < ordered.Count ? ordered[i + 1].Start : duration;
            segments.Add(new SkipSegment(kind.Value, ordered[i].Start, end));
        }
        return segments;
    }

    private static SegmentKind? Classify(string? name, ChapterKeywords keywords)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var normalized = name.Trim().ToLowerInvariant();
        if (keywords.Intro.Any(k => Matches(normalized, k))) return SegmentKind.Intro;
        if (keywords.Outro.Any(k => Matches(normalized, k))) return SegmentKind.Outro;
        return null;
    }

    /// <summary>Whole-word match at the start: equal to the keyword, or the keyword followed by ' ', ':' or '-'.</summary>
    private static bool Matches(string name, string keyword)
    {
        var k = keyword.Trim().ToLowerInvariant();
        if (k.Length == 0 || !name.StartsWith(k, StringComparison.Ordinal)) return false;
        return name.Length == k.Length || name[k.Length] is ' ' or ':' or '-';
    }

    /// <summary>Clamps to [0, duration], drops empty or sub-second segments, sorts by start.</summary>
    private static List<SkipSegment> Clean(IEnumerable<SkipSegment> segments, TimeSpan duration) =>
        segments
            .Select(s => s with { Start = Clamp(s.Start, duration), End = Clamp(s.End, duration) })
            .Where(s => s.End > s.Start && s.End - s.Start >= MinimumLength)
            .OrderBy(s => s.Start)
            .ToList();

    private static TimeSpan Clamp(TimeSpan value, TimeSpan duration) =>
        value < TimeSpan.Zero ? TimeSpan.Zero : value > duration ? duration : value;
}
