using Matinee.Core.Storage;

namespace Matinee.Core.Settings;

/// <summary><c>{dataDirectory}/settings.json</c>. A missing or corrupt file loads as <see cref="AppSettings.Default"/>.</summary>
public sealed class SettingsStore(string dataDirectory)
{
    private string FilePath => Path.Combine(dataDirectory, "settings.json");

    public AppSettings Load()
    {
        var settings = AtomicJsonFile.Read(FilePath, SettingsJsonContext.Default.AppSettings);
        // An explicit "DefaultTracks": null in the file would otherwise get through.
        return settings is null ? AppSettings.Default : settings with { DefaultTracks = settings.DefaultTracks ?? AppSettings.Default.DefaultTracks };
    }

    public Task SaveAsync(AppSettings settings, CancellationToken ct) =>
        AtomicJsonFile.WriteAsync(FilePath, settings, SettingsJsonContext.Default.AppSettings, ct);
}
