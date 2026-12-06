using System.Text.Json.Serialization;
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

    /// <summary>Completes once every save or update started before it has finished (a page reopened at once then reads
    /// what the page it replaces saved). Never call it from inside a change passed to <see cref="UpdateAsync"/>.</summary>
    public async Task FlushAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        _gate.Release();
    }

    /// <summary>Reads the current settings, applies <paramref name="change"/> and saves, as one step: two writers (the
    /// Settings page, the player keeping its volume) never undo each other's change.</summary>
    public async Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // A file that exists but can't be read right now throws here: better to drop this change than to write
            // the defaults over every other setting.
            var current = AtomicJsonFile.ReadStrict(FilePath, SettingsJsonContext.Default.SettingsFile)?.ToSettings() ?? AppSettings.Default;
            var updated = change(current);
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

/// <summary>The file's shape: every member nullable, so "absent" is told apart from a value, and null members aren't
/// written (the file is sparse; see <see cref="From"/>). The ignore is per member, not context-wide: a
/// <see cref="TrackPreference"/>'s null languages must still be written, as its constructor requires them. (The source-generated
/// serializer sets every init-only member of a record, giving absent ones <c>default</c> rather than the initializer.)</summary>
internal sealed class SettingsFile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TrackPreference? DefaultTracks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SeekStepSeconds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? AutoplayNext { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? HardwareDecoding { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? SeekBarPreviews { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? SubtitleScale { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SubtitleStyleFile? SubtitleStyle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? CacheMiB { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PreviewStorageMiB { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Volume { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? IntroKeywords { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? OutroKeywords { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AutoSkipMode? AutoSkip { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? AutomaticUpdateChecks { get; set; }

    /// <summary>Sparse: a member equal to its default is left out (null, not written), so the file pins only what the
    /// user changed and a later change of a default reaches them.</summary>
    public static SettingsFile From(AppSettings s)
    {
        var d = AppSettings.Default;
        return new()
        {
            DefaultTracks = s.DefaultTracks == d.DefaultTracks ? null : s.DefaultTracks,
            SeekStepSeconds = s.SeekStepSeconds == d.SeekStepSeconds ? null : s.SeekStepSeconds,
            AutoplayNext = s.AutoplayNext == d.AutoplayNext ? null : s.AutoplayNext,
            HardwareDecoding = s.HardwareDecoding == d.HardwareDecoding ? null : s.HardwareDecoding,
            SeekBarPreviews = s.SeekBarPreviews == d.SeekBarPreviews ? null : s.SeekBarPreviews,
            SubtitleScale = s.SubtitleScale.Equals(d.SubtitleScale) ? null : s.SubtitleScale,
            SubtitleStyle = SubtitleStyleFile.From(s.SubtitleStyle),
            CacheMiB = s.CacheMiB == d.CacheMiB ? null : s.CacheMiB,
            PreviewStorageMiB = s.PreviewStorageMiB == d.PreviewStorageMiB ? null : s.PreviewStorageMiB,
            Volume = s.Volume == d.Volume ? null : s.Volume,
            IntroKeywords = s.IntroKeywords.SequenceEqual(d.IntroKeywords) ? null : [.. s.IntroKeywords],
            OutroKeywords = s.OutroKeywords.SequenceEqual(d.OutroKeywords) ? null : [.. s.OutroKeywords],
            AutoSkip = s.AutoSkip == d.AutoSkip ? null : s.AutoSkip,
            AutomaticUpdateChecks = s.AutomaticUpdateChecks, // its default is null (not picked yet)
        };
    }

    public AppSettings ToSettings()
    {
        var d = AppSettings.Default;
        return new AppSettings
        {
            DefaultTracks = DefaultTracks is { } tracks
                ? Enum.IsDefined(tracks.SubtitleMode) ? tracks : tracks with { SubtitleMode = SubtitleMode.Off }
                : d.DefaultTracks,
            SeekStepSeconds = Math.Clamp(SeekStepSeconds ?? d.SeekStepSeconds, SettingsLimits.MinSeekStep, SettingsLimits.MaxSeekStep),
            AutoplayNext = AutoplayNext ?? d.AutoplayNext,
            HardwareDecoding = HardwareDecoding ?? d.HardwareDecoding,
            SeekBarPreviews = SeekBarPreviews ?? d.SeekBarPreviews,
            SubtitleScale = Math.Clamp(SubtitleScale is { } scale && double.IsFinite(scale) ? scale : d.SubtitleScale,
                SettingsLimits.MinSubtitleScale, SettingsLimits.MaxSubtitleScale),
            SubtitleStyle = SubtitleStyle?.ToStyle() ?? d.SubtitleStyle,
            CacheMiB = Math.Clamp(CacheMiB ?? d.CacheMiB, SettingsLimits.MinCacheMiB, SettingsLimits.MaxCacheMiB),
            PreviewStorageMiB = Math.Clamp(PreviewStorageMiB ?? d.PreviewStorageMiB,
                SettingsLimits.MinPreviewStorageMiB, SettingsLimits.MaxPreviewStorageMiB),
            Volume = Math.Clamp(Volume ?? d.Volume, 0, Playback.PlayerVolume.Max),
            IntroKeywords = IntroKeywords is null ? d.IntroKeywords : Segments.ChapterKeywords.Normalize(IntroKeywords),
            OutroKeywords = OutroKeywords is null ? d.OutroKeywords : Segments.ChapterKeywords.Normalize(OutroKeywords),
            AutoSkip = AutoSkip is { } skip && Enum.IsDefined(skip) ? skip : d.AutoSkip,
            AutomaticUpdateChecks = AutomaticUpdateChecks,
        };
    }
}

/// <summary>The file's shape of a <see cref="Settings.SubtitleStyle"/>: sparse like <see cref="SettingsFile"/> (only the
/// members the user changed are written; the whole object is left out when none is).</summary>
internal sealed class SubtitleStyleFile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Font { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TextColor { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? OutlineColor { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? OutlineSize { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? ShadowOffset { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? BackgroundBox { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Position { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OverrideEmbedded { get; set; }

    /// <summary>Null when the style is the default.</summary>
    public static SubtitleStyleFile? From(SubtitleStyle s)
    {
        var d = Settings.SubtitleStyle.Default;
        if (s == d) return null;
        return new()
        {
            Font = s.Font == d.Font ? null : s.Font,
            TextColor = s.TextColor == d.TextColor ? null : s.TextColor,
            OutlineColor = s.OutlineColor == d.OutlineColor ? null : s.OutlineColor,
            OutlineSize = s.OutlineSize.Equals(d.OutlineSize) ? null : s.OutlineSize,
            ShadowOffset = s.ShadowOffset.Equals(d.ShadowOffset) ? null : s.ShadowOffset,
            BackgroundBox = s.BackgroundBox == d.BackgroundBox ? null : s.BackgroundBox,
            Position = s.Position.Equals(d.Position) ? null : s.Position,
            OverrideEmbedded = s.OverrideEmbedded == d.OverrideEmbedded ? null : s.OverrideEmbedded,
        };
    }

    /// <summary>Missing members get their defaults; every value is clamped (<see cref="Settings.SubtitleStyle.Normalize"/>).</summary>
    public SubtitleStyle ToStyle()
    {
        var d = Settings.SubtitleStyle.Default;
        return new SubtitleStyle
        {
            Font = Font ?? d.Font,
            TextColor = TextColor ?? d.TextColor,
            OutlineColor = OutlineColor ?? d.OutlineColor,
            OutlineSize = OutlineSize ?? d.OutlineSize,
            ShadowOffset = ShadowOffset ?? d.ShadowOffset,
            BackgroundBox = BackgroundBox ?? d.BackgroundBox,
            Position = Position ?? d.Position,
            OverrideEmbedded = OverrideEmbedded ?? d.OverrideEmbedded,
        }.Normalize();
    }
}
