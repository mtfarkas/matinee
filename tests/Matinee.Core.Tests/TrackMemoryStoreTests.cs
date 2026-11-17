using Matinee.Core.Tracks;

namespace Matinee.Core.Tests;

public sealed class TrackMemoryStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "matinee-tests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "track-memory.json");
    private static readonly TrackPreference EngFull = new("eng", SubtitleMode.Full, "eng");
    private static readonly TrackPreference JpnForced = new("jpn", SubtitleMode.ForcedOnly, "eng");

    public TrackMemoryStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task RoundTripsAcrossInstances()
    {
        var first = new TrackMemoryStore(_dir);
        first.Set("series-1", EngFull);
        first.Set("series-2", JpnForced);
        await first.SaveAsync(CancellationToken.None);

        var second = new TrackMemoryStore(_dir);
        Assert.Equal(EngFull, second.Get("series-1"));
        Assert.Equal(JpnForced, second.Get("series-2"));
    }

    [Fact]
    public async Task EnumsAreWrittenAsStrings()
    {
        var store = new TrackMemoryStore(_dir);
        store.Set("series-1", JpnForced);
        await store.SaveAsync(CancellationToken.None);
        Assert.Contains("\"ForcedOnly\"", await File.ReadAllTextAsync(FilePath));
    }

    [Fact]
    public void UnknownSeriesReturnsNull()
    {
        var store = new TrackMemoryStore(_dir);
        store.Set("series-1", EngFull);
        Assert.Null(store.Get("series-2"));
    }

    [Fact]
    public void MissingFileStartsEmpty()
    {
        Assert.Null(new TrackMemoryStore(_dir).Get("series-1"));
    }

    [Fact]
    public async Task CorruptFileStartsEmptyAndIsOverwrittenOnSave()
    {
        await File.WriteAllTextAsync(FilePath, "{not json");
        var store = new TrackMemoryStore(_dir);
        Assert.Null(store.Get("series-1"));

        store.Set("series-1", EngFull);
        await store.SaveAsync(CancellationToken.None);
        Assert.Equal(EngFull, new TrackMemoryStore(_dir).Get("series-1"));
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public async Task SetOverwritesPreviousPreference()
    {
        var store = new TrackMemoryStore(_dir);
        store.Set("series-1", EngFull);
        store.Set("series-1", JpnForced);
        await store.SaveAsync(CancellationToken.None);
        Assert.Equal(JpnForced, new TrackMemoryStore(_dir).Get("series-1"));
    }

    [Fact]
    public async Task CreatesDataDirectoryIfMissing()
    {
        var nested = Path.Combine(_dir, "does", "not", "exist");
        var store = new TrackMemoryStore(nested);
        store.Set("series-1", EngFull);
        await store.SaveAsync(CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(nested, "track-memory.json")));
    }
}
