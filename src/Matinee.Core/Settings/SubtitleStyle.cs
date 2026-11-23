using System.Text.RegularExpressions;

namespace Matinee.Core.Settings;

/// <summary>How text subtitles look: mpv's <c>sub-*</c> style options. The defaults are mpv's own, so an untouched
/// style shows subtitles exactly as mpv would. Embedded ASS/SSA styling is left alone unless
/// <see cref="OverrideEmbedded"/> is on.</summary>
public sealed record SubtitleStyle
{
    public static SubtitleStyle Default { get; } = new();

    /// <summary>mpv <c>sub-font</c>: a font family name.</summary>
    public string Font { get; init; } = "sans-serif";

    /// <summary>mpv <c>sub-color</c>: <c>#RRGGBB</c> or <c>#AARRGGBB</c>.</summary>
    public string TextColor { get; init; } = "#FFFFFF";

    /// <summary>mpv <c>sub-outline-color</c>.</summary>
    public string OutlineColor { get; init; } = "#000000";

    /// <summary>mpv <c>sub-outline-size</c>, in scaled pixels (at a 720-line video).</summary>
    public double OutlineSize { get; init; } = 1.65;

    /// <summary>mpv <c>sub-shadow-offset</c>; 0 is no shadow.</summary>
    public double ShadowOffset { get; init; }

    /// <summary>mpv <c>sub-border-style=background-box</c>: a translucent box behind the text.</summary>
    public bool BackgroundBox { get; init; }

    /// <summary>mpv <c>sub-pos</c>: 100 is the bottom of the video, 0 the top.</summary>
    public double Position { get; init; } = 100;

    /// <summary>mpv <c>sub-ass-override=force</c> when on; off keeps mpv's default (<c>scale</c>): ASS subtitles keep
    /// their own styling, only the size applies.</summary>
    public bool OverrideEmbedded { get; init; }

    /// <summary>Every member in range: numbers clamped (a non-finite one gets its default), colours checked, the font
    /// trimmed (empty or overlong gets the default).</summary>
    public SubtitleStyle Normalize()
    {
        var d = Default;
        return new SubtitleStyle
        {
            Font = Font?.Trim() is { Length: > 0 and <= SubtitleLimits.MaxFontLength } font ? font : d.Font,
            TextColor = SubtitleLimits.Color(TextColor) ?? d.TextColor,
            OutlineColor = SubtitleLimits.Color(OutlineColor) ?? d.OutlineColor,
            OutlineSize = SubtitleLimits.Clamp(OutlineSize, d.OutlineSize, 0, SubtitleLimits.MaxOutlineSize),
            ShadowOffset = SubtitleLimits.Clamp(ShadowOffset, d.ShadowOffset, 0, SubtitleLimits.MaxShadowOffset),
            BackgroundBox = BackgroundBox,
            Position = SubtitleLimits.Clamp(Position, d.Position, 0, 100),
            OverrideEmbedded = OverrideEmbedded,
        };
    }
}

/// <summary>The ranges a <see cref="SubtitleStyle"/> is held to (the Settings sliders' ranges).</summary>
public static partial class SubtitleLimits
{
    public const int MaxFontLength = 100;
    public const double MaxOutlineSize = 6, MaxShadowOffset = 4;

    internal static double Clamp(double value, double fallback, double min, double max) =>
        Math.Clamp(double.IsFinite(value) ? value : fallback, min, max);

    /// <summary><c>#RRGGBB</c> or <c>#AARRGGBB</c>, upper-cased; null when it's neither.</summary>
    public static string? Color(string? value) =>
        value is not null && HexColor().IsMatch(value) ? value.ToUpperInvariant() : null;

    [GeneratedRegex("^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexColor();
}
