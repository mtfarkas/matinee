using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Matinee.Core.Settings;

namespace Matinee.App.Features.Settings;

/// <summary>A colour in a picker: "Yellow", <c>#FFFF00</c>.</summary>
public sealed record ColorChoice(string Name, string Hex);

/// <summary>
/// The Settings page's "Subtitle style" card: font, colours, outline, shadow, box, position, the ASS override, and
/// the preview. Each change saves only its own member through <c>save</c> (the page's single-setting update).
/// </summary>
public sealed partial class SubtitleStyleSettings(Action<Func<SubtitleStyle, SubtitleStyle>> save) : ObservableObject
{
    private static readonly ColorChoice[] TextPresets =
    [
        new("White", "#FFFFFF"), new("Yellow", "#FFFF00"), new("Light grey", "#C8C8C8"), new("Cyan", "#00FFFF"),
        new("Green", "#00FF00"),
    ];

    private static readonly ColorChoice[] OutlinePresets =
    [
        new("Black", "#000000"), new("Dark grey", "#404040"), new("Grey", "#808080"), new("White", "#FFFFFF"),
    ];

    private bool _loading;

    /// <summary>The installed font families; tests swap it.</summary>
    public Func<IEnumerable<string>> SystemFonts { get; set; } = InstalledFonts;

    private static IEnumerable<string> InstalledFonts()
    {
        try
        {
            return Avalonia.Media.FontManager.Current.SystemFonts.Select(f => f.Name).ToList();
        }
        catch (InvalidOperationException)
        {
            return []; // no font manager (view-model tests without Avalonia): the default font only
        }
    }

    [ObservableProperty] public partial IReadOnlyList<string> Fonts { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ColorChoice> TextColors { get; private set; } = TextPresets;
    [ObservableProperty] public partial IReadOnlyList<ColorChoice> OutlineColors { get; private set; } = OutlinePresets;

    [ObservableProperty] public partial string? Font { get; set; }
    [ObservableProperty] public partial ColorChoice? TextColor { get; set; }
    [ObservableProperty] public partial ColorChoice? OutlineColor { get; set; }
    [ObservableProperty] public partial double OutlineSize { get; set; }
    [ObservableProperty] public partial double ShadowOffset { get; set; }
    [ObservableProperty] public partial bool BackgroundBox { get; set; }
    [ObservableProperty] public partial double Position { get; set; }
    [ObservableProperty] public partial bool OverrideEmbedded { get; set; }

    /// <summary>The style as it stands, for the preview.</summary>
    [ObservableProperty] public partial SubtitleStyle Preview { get; private set; } = SubtitleStyle.Default;

    /// <summary>The subtitle size (the Subtitles card's slider), for the preview.</summary>
    [ObservableProperty] public partial double PreviewScale { get; set; } = 1.0;

    public double MaxOutlineSize => SubtitleLimits.MaxOutlineSize;
    public double MaxShadowOffset => SubtitleLimits.MaxShadowOffset;

    /// <summary>Shows <paramref name="style"/> without saving anything.</summary>
    public void Load(SubtitleStyle style, double scale)
    {
        _loading = true;
        try
        {
            var fonts = SystemFonts().Where(f => !string.IsNullOrWhiteSpace(f) && f != SubtitleStyle.Default.Font)
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            if (style.Font != SubtitleStyle.Default.Font && !fonts.Contains(style.Font, StringComparer.OrdinalIgnoreCase))
                fonts.Insert(0, style.Font); // saved but not installed (any more): keep it pickable
            Fonts = [SubtitleStyle.Default.Font, .. fonts];
            TextColors = WithCustom(TextPresets, style.TextColor);
            OutlineColors = WithCustom(OutlinePresets, style.OutlineColor);
            Font = Fonts.FirstOrDefault(f => string.Equals(f, style.Font, StringComparison.OrdinalIgnoreCase)) ?? style.Font;
            TextColor = TextColors.First(c => c.Hex == style.TextColor);
            OutlineColor = OutlineColors.First(c => c.Hex == style.OutlineColor);
            OutlineSize = style.OutlineSize;
            ShadowOffset = style.ShadowOffset;
            BackgroundBox = style.BackgroundBox;
            Position = style.Position;
            OverrideEmbedded = style.OverrideEmbedded;
            PreviewScale = scale;
            Preview = style;
        }
        finally
        {
            _loading = false;
        }
    }

    private static IReadOnlyList<ColorChoice> WithCustom(ColorChoice[] presets, string hex) =>
        presets.Any(c => c.Hex == hex) ? presets : [.. presets, new ColorChoice($"Custom ({hex})", hex)];

    [RelayCommand]
    private void Reset()
    {
        Load(SubtitleStyle.Default, PreviewScale);
        save(_ => SubtitleStyle.Default);
    }

    partial void OnFontChanged(string? value)
    {
        if (value is not null) Change(s => s with { Font = value });
    }

    partial void OnTextColorChanged(ColorChoice? value)
    {
        if (value is not null) Change(s => s with { TextColor = value.Hex });
    }

    partial void OnOutlineColorChanged(ColorChoice? value)
    {
        if (value is not null) Change(s => s with { OutlineColor = value.Hex });
    }

    partial void OnOutlineSizeChanged(double value) => Change(s => s with { OutlineSize = Math.Round(value, 2) });
    partial void OnShadowOffsetChanged(double value) => Change(s => s with { ShadowOffset = Math.Round(value, 2) });
    partial void OnBackgroundBoxChanged(bool value) => Change(s => s with { BackgroundBox = value });
    partial void OnPositionChanged(double value) => Change(s => s with { Position = Math.Round(value) });
    partial void OnOverrideEmbeddedChanged(bool value) => Change(s => s with { OverrideEmbedded = value });

    /// <summary>Updates the preview and saves just this member (applied to what's stored, so nothing else is undone).</summary>
    private void Change(Func<SubtitleStyle, SubtitleStyle> change)
    {
        if (_loading) return;
        Preview = change(Preview).Normalize();
        save(s => change(s).Normalize());
    }
}
