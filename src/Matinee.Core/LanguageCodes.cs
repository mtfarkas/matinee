using System.Collections.Frozen;

namespace Matinee.Core;

/// <summary>Normalizes language tags to lowercase ISO 639-2/B ("eng", "ger", "fre"), or "und" when unknown.</summary>
public static class LanguageCodes
{
    public const string Undetermined = "und";

    // ISO 639-1 -> ISO 639-2/B for common languages.
    private static readonly FrozenDictionary<string, string> TwoLetter = new Dictionary<string, string>
    {
        ["en"] = "eng", ["de"] = "ger", ["fr"] = "fre", ["es"] = "spa", ["it"] = "ita", ["pt"] = "por",
        ["nl"] = "dut", ["sv"] = "swe", ["no"] = "nor", ["nb"] = "nob", ["nn"] = "nno", ["da"] = "dan",
        ["fi"] = "fin", ["is"] = "ice", ["pl"] = "pol", ["cs"] = "cze", ["sk"] = "slo", ["hu"] = "hun",
        ["ro"] = "rum", ["bg"] = "bul", ["hr"] = "hrv", ["sr"] = "srp", ["sl"] = "slv", ["uk"] = "ukr",
        ["ru"] = "rus", ["el"] = "gre", ["tr"] = "tur", ["he"] = "heb", ["ar"] = "ara", ["fa"] = "per",
        ["hi"] = "hin", ["th"] = "tha", ["vi"] = "vie", ["id"] = "ind", ["ms"] = "may", ["zh"] = "chi",
        ["ja"] = "jpn", ["ko"] = "kor", ["et"] = "est", ["lv"] = "lav", ["lt"] = "lit", ["ca"] = "cat",
        ["eu"] = "baq", ["gl"] = "glg", ["cy"] = "wel", ["ga"] = "gle", ["sq"] = "alb", ["mk"] = "mac",
        ["hy"] = "arm", ["ka"] = "geo", ["my"] = "bur", ["ta"] = "tam", ["te"] = "tel", ["bn"] = "ben",
        ["ur"] = "urd", ["tl"] = "tgl",
    }.ToFrozenDictionary();

    // ISO 639-2/T (terminology) -> 639-2/B (bibliographic) where they differ.
    private static readonly FrozenDictionary<string, string> TerminologyToBibliographic = new Dictionary<string, string>
    {
        ["deu"] = "ger", ["fra"] = "fre", ["ces"] = "cze", ["zho"] = "chi", ["nld"] = "dut", ["fas"] = "per",
        ["ron"] = "rum", ["slk"] = "slo", ["sqi"] = "alb", ["mkd"] = "mac", ["msa"] = "may", ["mya"] = "bur",
        ["hye"] = "arm", ["kat"] = "geo", ["eus"] = "baq", ["isl"] = "ice", ["cym"] = "wel", ["ell"] = "gre",
    }.ToFrozenDictionary();

    public static string Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Undetermined;

        var span = code.AsSpan().Trim();
        var region = span.IndexOfAny('-', '_');
        if (region >= 0) span = span[..region];
        if (span.IsEmpty) return Undetermined;

        var lower = span.ToString().ToLowerInvariant();
        return lower.Length switch
        {
            2 => TwoLetter.GetValueOrDefault(lower, lower),
            3 => TerminologyToBibliographic.GetValueOrDefault(lower, lower),
            _ => lower,
        };
    }
}
