using System.Text.Json;

namespace Matinee.Core.Tracks;

/// <summary>
/// Per-series audio/subtitle preferences, persisted to <c>{dataDirectory}/track-memory.json</c>
/// (a JSON object keyed by series id). Loads lazily; a missing or corrupt file starts empty.
/// </summary>
public sealed class TrackMemoryStore(string dataDirectory)
{
    private const string FileName = "track-memory.json";
    private Dictionary<string, TrackPreference>? _entries;

    private string FilePath => Path.Combine(dataDirectory, FileName);

    public TrackPreference? Get(string seriesId) => Entries.GetValueOrDefault(seriesId);

    public void Set(string seriesId, TrackPreference preference) => Entries[seriesId] = preference;

    public async Task SaveAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(dataDirectory);
        var tmp = FilePath + ".tmp";
        await using (var stream = File.Create(tmp))
            await JsonSerializer.SerializeAsync(stream, Entries, TrackMemoryJsonContext.Default.DictionaryStringTrackPreference, ct);
        File.Move(tmp, FilePath, overwrite: true);
    }

    private Dictionary<string, TrackPreference> Entries => _entries ??= Load();

    private Dictionary<string, TrackPreference> Load()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            return JsonSerializer.Deserialize(stream, TrackMemoryJsonContext.Default.DictionaryStringTrackPreference) ?? [];
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return [];
        }
    }
}
