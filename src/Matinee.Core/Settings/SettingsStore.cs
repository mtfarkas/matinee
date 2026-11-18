using Matinee.Core.Storage;

namespace Matinee.Core.Settings;

/// <summary><c>{dataDirectory}/settings.json</c>. A missing or corrupt file loads as <see cref="AppSettings.Default"/>;
/// a member missing from the file (an older version, a hand edit) gets its default.</summary>
public sealed class SettingsStore(string dataDirectory)
{
    private string FilePath => Path.Combine(dataDirectory, "settings.json");

    public AppSettings Load() =>
        AtomicJsonFile.Read(FilePath, SettingsJsonContext.Default.SettingsFile)?.ToSettings() ?? AppSettings.Default;

    public Task SaveAsync(AppSettings settings, CancellationToken ct) =>
        AtomicJsonFile.WriteAsync(FilePath, SettingsFile.From(settings), SettingsJsonContext.Default.SettingsFile, ct);
}

/// <summary>The file's shape: every member nullable, so "absent" is told apart from a value. (The source-generated
/// serializer sets every init-only member of a record, giving absent ones <c>default</c> rather than the initializer.)</summary>
internal sealed class SettingsFile
{
    public TrackPreference? DefaultTracks { get; set; }
    public int? SeekStepSeconds { get; set; }
    public bool? AutoplayNext { get; set; }
    public bool? HardwareDecoding { get; set; }
    public double? SubtitleScale { get; set; }
    public int? CacheMiB { get; set; }
    public int? Volume { get; set; }

    public static SettingsFile From(AppSettings s) => new()
    {
        DefaultTracks = s.DefaultTracks,
        SeekStepSeconds = s.SeekStepSeconds,
        AutoplayNext = s.AutoplayNext,
        HardwareDecoding = s.HardwareDecoding,
        SubtitleScale = s.SubtitleScale,
        CacheMiB = s.CacheMiB,
        Volume = s.Volume,
    };

    public AppSettings ToSettings()
    {
        var d = AppSettings.Default;
        return new AppSettings
        {
            DefaultTracks = DefaultTracks ?? d.DefaultTracks,
            SeekStepSeconds = SeekStepSeconds ?? d.SeekStepSeconds,
            AutoplayNext = AutoplayNext ?? d.AutoplayNext,
            HardwareDecoding = HardwareDecoding ?? d.HardwareDecoding,
            SubtitleScale = SubtitleScale ?? d.SubtitleScale,
            CacheMiB = CacheMiB ?? d.CacheMiB,
            Volume = Volume ?? d.Volume,
        };
    }
}
