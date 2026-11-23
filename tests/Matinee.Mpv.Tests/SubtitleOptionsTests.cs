using System.Globalization;
using Matinee.Core.Settings;

namespace Matinee.Mpv.Tests;

public class SubtitleOptionsTests
{
    private static Dictionary<string, string> Map(SubtitleStyle style, double scale = 1.0) =>
        SubtitleOptions.For(style, scale).ToDictionary(o => o.Name, o => o.Value);

    [Fact]
    public void DefaultStyleMapsToMpvValues()
    {
        Assert.Equal(new Dictionary<string, string>
        {
            ["sub-scale"] = "1",
            ["sub-font"] = "sans-serif",
            ["sub-color"] = "#FFFFFF",
            ["sub-outline-color"] = "#000000",
            ["sub-outline-size"] = "1.65",
            ["sub-shadow-offset"] = "0",
            ["sub-border-style"] = "outline-and-shadow",
            ["sub-pos"] = "100",
            ["sub-ass-override"] = "scale",
        }, Map(SubtitleStyle.Default));
    }

    [Fact]
    public void BoxAndOverrideSwitchTheirOptions()
    {
        var map = Map(SubtitleStyle.Default with { BackgroundBox = true, OverrideEmbedded = true });

        Assert.Equal("background-box", map["sub-border-style"]);
        Assert.Equal("force", map["sub-ass-override"]);
    }

    [Fact]
    public void NumbersUseInvariantCulture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("hu-HU"); // decimal comma
        try
        {
            var map = Map(SubtitleStyle.Default with { OutlineSize = 2.5, ShadowOffset = 0.75, Position = 87.5 }, scale: 1.25);

            Assert.Equal(("2.5", "0.75", "87.5", "1.25"), (map["sub-outline-size"], map["sub-shadow-offset"], map["sub-pos"], map["sub-scale"]));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void StyleIsNormalizedBeforeMapping()
    {
        var map = Map(SubtitleStyle.Default with { Position = 400, TextColor = "bogus", Font = " " });

        Assert.Equal(("100", "#FFFFFF", "sans-serif"), (map["sub-pos"], map["sub-color"], map["sub-font"]));
    }

    /// <summary>The pinned libmpv knows every option, and an untouched style is exactly mpv's default look.</summary>
    [Fact]
    public void EveryOptionExistsAndDefaultsAreMpvs()
    {
        using var mpv = MpvHandle.Create();
        mpv.SetOption("config", "no");
        mpv.SetOption("vo", "null");
        mpv.SetOption("ao", "null");
        mpv.SetOption("idle", "yes");
        mpv.Initialize();
        foreach (var (name, value) in SubtitleOptions.For(SubtitleStyle.Default, 1.0))
        {
            var mpvDefault = mpv.GetString($"option-info/{name}/default-value");
            Assert.True(mpvDefault is not null, $"{name} is not an mpv option");
            Assert.True(Same(value, mpvDefault), $"{name}: Matinee's default {value}, mpv's {mpvDefault}");
            mpv.SetOption(name, value); // and mpv accepts the value
        }
    }

    // mpv prints colours as #AARRGGBB and numbers with six decimals.
    private static bool Same(string ours, string mpvs) =>
        double.TryParse(ours, CultureInfo.InvariantCulture, out var a) && double.TryParse(mpvs, CultureInfo.InvariantCulture, out var b)
            ? Math.Abs(a - b) < 1e-6
            : string.Equals(ours.Length == 7 && ours[0] == '#' ? "#FF" + ours[1..] : ours, mpvs, StringComparison.OrdinalIgnoreCase);
}
