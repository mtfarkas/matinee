using Matinee.Core.Storage;

namespace Matinee.Core.Tracks;

/// <summary>
/// Per-series audio/subtitle preferences, persisted to <c>{dataDirectory}/track-memory.json</c>
/// (a JSON object keyed by series id). Loads lazily; a missing, corrupt or unreadable file starts empty.
/// Safe to call from several threads; overlapping saves run one at a time.
/// </summary>
public sealed class TrackMemoryStore(string dataDirectory)
{
    private const string FileName = "track-memory.json";
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private Dictionary<string, TrackPreference>? _entries;

    private string FilePath => Path.Combine(dataDirectory, FileName);

    public TrackPreference? Get(string seriesId)
    {
        lock (_gate) return Entries.GetValueOrDefault(seriesId);
    }

    public void Set(string seriesId, TrackPreference preference)
    {
        lock (_gate) Entries[seriesId] = preference;
    }

    /// <summary>The user picked tracks for an episode of <paramref name="seriesId"/> (details page or mid-playback): the
    /// pick becomes the series' preference, by language, mode and title tag (<see cref="TrackPreferences.FromPick"/>).</summary>
    public void RememberPick(string seriesId, AudioTrack? audio, SubtitleTrack? subtitle)
    {
        lock (_gate) Entries[seriesId] = TrackPreferences.FromPick(audio, subtitle, Entries.GetValueOrDefault(seriesId));
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        Dictionary<string, TrackPreference> snapshot;
        lock (_gate) snapshot = new Dictionary<string, TrackPreference>(Entries);

        await _saveGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await AtomicJsonFile.WriteAsync(FilePath, snapshot, TrackMemoryJsonContext.Default.DictionaryStringTrackPreference, ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>Saves; false when the file can't be written (the preferences stay in memory for this run, and the next
    /// change saves again).</summary>
    public async Task<bool> TrySaveAsync()
    {
        try
        {
            await SaveAsync(CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Callers hold _gate. A file locked by antivirus or a sync client reads as empty, as a missing or corrupt one does.
    private Dictionary<string, TrackPreference> Entries =>
        _entries ??= AtomicJsonFile.Read(FilePath, TrackMemoryJsonContext.Default.DictionaryStringTrackPreference) ?? [];
}
