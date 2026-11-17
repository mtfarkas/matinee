using System.Text.Json;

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

    public async Task SaveAsync(CancellationToken ct)
    {
        Dictionary<string, TrackPreference> snapshot;
        lock (_gate) snapshot = new Dictionary<string, TrackPreference>(Entries);

        await _saveGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(dataDirectory);
            var tmp = FilePath + ".tmp";
            await using (var stream = File.Create(tmp))
            {
                await JsonSerializer.SerializeAsync(stream, snapshot, TrackMemoryJsonContext.Default.DictionaryStringTrackPreference, ct)
                    .ConfigureAwait(false);
                stream.Flush(flushToDisk: true); // so a power cut can't leave a zero-length file after the move
            }
            File.Move(tmp, FilePath, overwrite: true);
        }
        finally
        {
            _saveGate.Release();
        }
    }

    // Callers hold _gate.
    private Dictionary<string, TrackPreference> Entries => _entries ??= Load();

    private Dictionary<string, TrackPreference> Load()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            return JsonSerializer.Deserialize(stream, TrackMemoryJsonContext.Default.DictionaryStringTrackPreference) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // IOException covers missing file/directory and a file locked by antivirus or a sync client.
            return [];
        }
    }
}
