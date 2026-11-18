using System.Globalization;
using Matinee.Core;

namespace Matinee.App.Formatting;

/// <summary>A language in a picker. <see cref="Code"/> is ISO 639-2/B (what track memory stores), or null for
/// "File default" / "None".</summary>
public sealed record LanguageOption(string? Code, string Label)
{
    public override string ToString() => Label;
}

/// <summary>The languages the settings pickers offer, from .NET's neutral cultures.</summary>
public static class LanguageNames
{
    private static readonly Lazy<IReadOnlyList<LanguageOption>> AllLazy = new(Build);

    /// <summary>Codes folded to 639-2/B (deu → ger), "und" left out, one entry per code, sorted by English name.</summary>
    public static IReadOnlyList<LanguageOption> All => AllLazy.Value;

    /// <summary>A known code (any form <see cref="LanguageCodes.Normalize"/> accepts) → its option; an unknown one →
    /// itself as the label, so a stored preference is never silently replaced.</summary>
    public static LanguageOption For(string code)
    {
        var normalized = LanguageCodes.Normalize(code);
        return All.FirstOrDefault(l => l.Code == normalized) ?? new LanguageOption(normalized, normalized);
    }

    private static IReadOnlyList<LanguageOption> Build() =>
        CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .Where(c => c.ThreeLetterISOLanguageName.Length == 3 && !string.IsNullOrWhiteSpace(c.EnglishName))
            .Select(c => new LanguageOption(LanguageCodes.Normalize(c.ThreeLetterISOLanguageName), c.EnglishName))
            .Where(l => l.Code != LanguageCodes.Undetermined)
            .GroupBy(l => l.Code)
            .Select(g => g.OrderBy(l => l.Label.Length).First()) // "Chinese" over "Chinese (Simplified)"
            .OrderBy(l => l.Label, StringComparer.CurrentCulture)
            .ToList();
}
