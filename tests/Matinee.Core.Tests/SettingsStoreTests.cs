using Matinee.Core.Settings;

namespace Matinee.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "matinee-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void SettingsDefaultWhenMissing()
    {
        var settings = new SettingsStore(_dir).Load();

        Assert.Equal(AppSettings.Default, settings);
        Assert.Equal(new TrackPreference(null, SubtitleMode.Off, null), settings.DefaultTracks);
    }

    [Fact]
    public async Task SettingsRoundTrip()
    {
        var custom = AppSettings.Default with { DefaultTracks = new TrackPreference("hun", SubtitleMode.ForcedOnly, "eng") };
        await new SettingsStore(_dir).SaveAsync(custom, CancellationToken.None);

        Assert.Equal(custom, new SettingsStore(_dir).Load());
    }

    [Fact]
    public async Task CorruptSettingsFallBackToDefault()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "settings.json"), "{not json");

        Assert.Equal(AppSettings.Default, new SettingsStore(_dir).Load());
    }

    [Fact]
    public async Task SettingsWithMissingFieldsKeepDefaults()
    {
        // A settings file from an older version (or hand-edited) lacks newer members.
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "settings.json"), "{}");

        Assert.Equal(AppSettings.Default, new SettingsStore(_dir).Load());
    }
}
