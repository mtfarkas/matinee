using Matinee.Core.Storage;

namespace Matinee.Core.Settings;

/// <summary><c>{dataDirectory}/settings.json</c>. A missing or corrupt file loads as <see cref="AppSettings.Default"/>;
/// a member missing from the file (an older version, a hand edit) gets its default, and every value is clamped into
/// range (<see cref="SettingsLimits"/>).</summary>
public sealed class SettingsStore(string dataDirectory)
{
    // One writer at a time: concurrent saves would share the .tmp file, and a read-modify-write must not interleave.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string FilePath => Path.Combine(dataDirectory, "settings.json");

    public AppSettings Load() =>
        AtomicJsonFile.Read(FilePath, SettingsJsonContext.Default.SettingsFile)?.ToSettings() ?? AppSettings.Default;

    public async Task SaveAsync(AppSettings settings, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await WriteAsync(settings, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Reads the current settings, applies <paramref name="change"/> and saves, as one step: two writers (the
    /// Settings page, the player keeping its volume) never undo each other's change.</summary>
    public async Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var updated = change(Load());
            await WriteAsync(updated, ct).ConfigureAwait(false);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    private Task WriteAsync(AppSettings settings, CancellationToken ct) =>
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
    public List<string>? IntroKeywords { get; set; }
    public List<string>? OutroKeywords { get; set; }

    public static SettingsFile From(AppSettings s) => new()
    {
        DefaultTracks = s.DefaultTracks,
        SeekStepSeconds = s.SeekStepSeconds,
        AutoplayNext = s.AutoplayNext,
        HardwareDecoding = s.HardwareDecoding,
        SubtitleScale = s.SubtitleScale,
        CacheMiB = s.CacheMiB,
        Volume = s.Volume,
        IntroKeywords = [.. s.IntroKeywords],
        OutroKeywords = [.. s.OutroKeywords],
    };

    public AppSettings ToSettings()
    {
        var d = AppSettings.Default;
        return new AppSettings
        {
            DefaultTracks = DefaultTracks ?? d.DefaultTracks,
            SeekStepSeconds = Math.Clamp(SeekStepSeconds ?? d.SeekStepSeconds, SettingsLimits.MinSeekStep, SettingsLimits.MaxSeekStep),
            AutoplayNext = AutoplayNext ?? d.AutoplayNext,
            HardwareDecoding = HardwareDecoding ?? d.HardwareDecoding,
            SubtitleScale = Math.Clamp(SubtitleScale is { } scale && double.IsFinite(scale) ? scale : d.SubtitleScale,
                SettingsLimits.MinSubtitleScale, SettingsLimits.MaxSubtitleScale),
            CacheMiB = Math.Clamp(CacheMiB ?? d.CacheMiB, SettingsLimits.MinCacheMiB, SettingsLimits.MaxCacheMiB),
            Volume = Math.Clamp(Volume ?? d.Volume, 0, 100),
            IntroKeywords = IntroKeywords is null ? d.IntroKeywords : Keywords(IntroKeywords),
            OutroKeywords = OutroKeywords is null ? d.OutroKeywords : Keywords(OutroKeywords),
        };
    }

    /// <summary>Trimmed, lowercased, no empty entries, no duplicates. An empty list stays empty: "none".</summary>
    public static IReadOnlyList<string> Keywords(IEnumerable<string?> entries) =>
        entries.Select(e => e?.Trim().ToLowerInvariant() ?? "").Where(e => e.Length > 0).Distinct().ToList();
}
