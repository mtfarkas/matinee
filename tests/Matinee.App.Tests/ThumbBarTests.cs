using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Matinee.App.Platform.Windows;
using SkiaSharp;

namespace Matinee.App.Tests;

[SupportedOSPlatform("windows")]
public class ThumbBarTests
{
    [WindowsFact]
    public void ThumbButtonHasTheNativeLayout()
    {
        // THUMBBUTTON on x64: DWORD, UINT, UINT, (pad), HICON, WCHAR[260], DWORD, (pad).
        Assert.Equal(552, Marshal.SizeOf<ThumbBar.ThumbButton>());
        Assert.Equal(16, (int)Marshal.OffsetOf<ThumbBar.ThumbButton>(nameof(ThumbBar.ThumbButton.Icon)));
        Assert.Equal(544, (int)Marshal.OffsetOf<ThumbBar.ThumbButton>(nameof(ThumbBar.ThumbButton.Flags)));
    }

    [WindowsFact]
    public void TheTaskbarListIsCreated()
    {
        var taskbar = ThumbBar.CreateTaskbarList();
        Assert.NotEqual(0, taskbar);
        WinRt.Release(taskbar);
    }

    [WindowsFact]
    public void GlyphsRenderCentredWithStraightAlpha()
    {
        using var typeface = SKTypeface.FromFamilyName("Segoe MDL2 Assets");
        Assert.SkipWhen(typeface.FamilyName != "Segoe MDL2 Assets", "Segoe MDL2 Assets isn't installed");

        var pixels = ThumbBarIcons.Render(typeface, ThumbBarIcons.PlayGlyph, 16, SKColors.White);

        Assert.Equal(16 * 16 * 4, pixels.Length);
        var drawn = Enumerable.Range(0, 256).Where(i => pixels[i * 4 + 3] > 0).ToList();
        Assert.NotEmpty(drawn);
        // White stays white at every alpha (not darkened by premultiplication).
        Assert.All(drawn, i => Assert.Equal(255, pixels[i * 4]));
        // Roughly centred: the drawn pixels' mean column and row are near the middle.
        Assert.InRange(drawn.Average(i => i % 16), 5.5, 9.5);
        Assert.InRange(drawn.Average(i => i / 16), 5.5, 9.5);
    }

    [WindowsFact]
    public void IconsAreCreated()
    {
        using (var typeface = SKTypeface.FromFamilyName("Segoe MDL2 Assets"))
            Assert.SkipWhen(typeface.FamilyName != "Segoe MDL2 Assets", "Segoe MDL2 Assets isn't installed");

        using var icons = ThumbBarIcons.Create(16, lightTaskbar: false);

        Assert.NotEqual(0, icons.Play);
        Assert.NotEqual(0, icons.Pause);
        Assert.NotEqual(0, icons.Next);
    }
}
