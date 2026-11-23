using Matinee.App.Features.Settings;
using Matinee.Core.Settings;

namespace Matinee.App.Tests;

public sealed class SubtitleStyleSettingsTests : IDisposable
{
    private readonly ShellFixture _f = new();

    public void Dispose() => _f.Dispose();

    private async Task<SettingsViewModel> Loaded()
    {
        var page = new SettingsViewModel(_f.Context);
        page.SubtitleStyle.SystemFonts = () => ["Arial", "Segoe UI", "Consolas"];
        await page.OnNavigatedToAsync(CancellationToken.None);
        return page;
    }

    private async Task<AppSettings> Saved(SettingsViewModel page)
    {
        await page.PendingSave!;
        return _f.Settings.Load();
    }

    [Fact]
    public async Task LoadsTheSavedStyleWithoutSaving()
    {
        await _f.Settings.SaveAsync(AppSettings.Default with
        {
            SubtitleStyle = SubtitleStyle.Default with { Font = "Arial", TextColor = "#FFFF00", Position = 85, BackgroundBox = true },
        }, CancellationToken.None);

        var page = await Loaded();
        var style = page.SubtitleStyle;

        Assert.Equal("Arial", style.Font);
        Assert.Equal("#FFFF00", style.TextColor?.Hex);
        Assert.Equal(85, style.Position);
        Assert.True(style.BackgroundBox);
        Assert.Null(page.PendingSave);
    }

    [Fact]
    public async Task FontsAreDefaultThenTheSystemsSorted()
    {
        var style = (await Loaded()).SubtitleStyle;

        Assert.Equal(["sans-serif", "Arial", "Consolas", "Segoe UI"], style.Fonts);
    }

    [Fact]
    public async Task AMissingSavedFontStaysInTheList()
    {
        await _f.Settings.SaveAsync(AppSettings.Default with { SubtitleStyle = SubtitleStyle.Default with { Font = "Gone Sans" } },
            CancellationToken.None);

        var style = (await Loaded()).SubtitleStyle;

        Assert.Contains("Gone Sans", style.Fonts);
        Assert.Equal("Gone Sans", style.Font);
    }

    [Fact]
    public async Task EachChangeSavesOnlyItsMember()
    {
        await _f.Settings.SaveAsync(AppSettings.Default with { SeekStepSeconds = 30, SubtitleStyle = SubtitleStyle.Default with { Position = 90 } },
            CancellationToken.None);
        var page = await Loaded();

        page.SubtitleStyle.OutlineSize = 3;
        var saved = await Saved(page);
        Assert.Equal(SubtitleStyle.Default with { Position = 90, OutlineSize = 3 }, saved.SubtitleStyle);
        Assert.Equal(30, saved.SeekStepSeconds);

        page.SubtitleStyle.Font = "Consolas";
        page.SubtitleStyle.TextColor = page.SubtitleStyle.TextColors.Single(c => c.Hex == "#FFFF00");
        page.SubtitleStyle.OutlineColor = page.SubtitleStyle.OutlineColors.Single(c => c.Hex == "#404040");
        page.SubtitleStyle.ShadowOffset = 1.5;
        page.SubtitleStyle.BackgroundBox = true;
        page.SubtitleStyle.OverrideEmbedded = true;
        page.SubtitleStyle.Position = 75;
        saved = await Saved(page);

        Assert.Equal(new SubtitleStyle
        {
            Font = "Consolas", TextColor = "#FFFF00", OutlineColor = "#404040", OutlineSize = 3, ShadowOffset = 1.5,
            BackgroundBox = true, OverrideEmbedded = true, Position = 75,
        }, saved.SubtitleStyle);
    }

    [Fact]
    public async Task AHandEditedColourShowsAsCustom()
    {
        await _f.Settings.SaveAsync(AppSettings.Default with { SubtitleStyle = SubtitleStyle.Default with { TextColor = "#80123456" } },
            CancellationToken.None);

        var style = (await Loaded()).SubtitleStyle;

        Assert.Equal("#80123456", style.TextColor?.Hex);
        Assert.Equal("Custom (#80123456)", style.TextColor?.Name);
        Assert.Contains(style.TextColor, style.TextColors);
    }

    [Fact]
    public async Task ResetPutsMpvsDefaultsBack()
    {
        await _f.Settings.SaveAsync(AppSettings.Default with { SubtitleStyle = SubtitleStyle.Default with { Position = 70, ShadowOffset = 2 } },
            CancellationToken.None);
        var page = await Loaded();

        page.SubtitleStyle.ResetCommand.Execute(null);

        Assert.Equal(SubtitleStyle.Default, (await Saved(page)).SubtitleStyle);
        Assert.Equal(100, page.SubtitleStyle.Position);
    }

    [Fact]
    public async Task PreviewFollowsTheStyleAndTheSize()
    {
        var page = await Loaded();

        page.SubtitleStyle.Position = 60;
        page.SubtitleSizePercent = 150;

        Assert.Equal(60, page.SubtitleStyle.Preview.Position);
        Assert.Equal(1.5, page.SubtitleStyle.PreviewScale);
        await page.PendingSave!;
    }
}
