using Matinee.Core.Storage;

namespace Matinee.Core.Settings;

/// <summary>The main window's normal-state bounds, in screen pixels, and whether it was maximized.</summary>
public sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized);

/// <summary>What the UI remembers between launches that isn't a setting: the window, and each grid's sort and filter.</summary>
public sealed record UiState(WindowPlacement? Window, IReadOnlyDictionary<string, LibraryQuery> Queries)
{
    public static UiState Empty { get; } = new(null, new Dictionary<string, LibraryQuery>());
}

/// <summary>The file shape. Sort is kept as text so a value this version doesn't know falls back to the default for
/// that grid instead of losing the whole file.</summary>
internal sealed record UiStateFile(WindowPlacement? Window, Dictionary<string, LibraryQueryFile>? Queries);

internal sealed record LibraryQueryFile(string? Sort, bool Descending, bool UnwatchedOnly, bool FavoritesOnly);

/// <summary>
/// <c>ui-state.json</c> in the data directory. Reads are lenient (missing or corrupt = empty); a write that fails is
/// dropped, because remembering a window position must never break closing the window.
/// </summary>
public sealed class UiStateStore(string dataDirectory)
{
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, LibraryQuery> _pending = []; // saved, maybe not yet on disk
    private Task _tail = Task.CompletedTask; // the last queued write

    private string FilePath => Path.Combine(dataDirectory, "ui-state.json");

    /// <summary>What's on disk, with queued grid choices laid over it.</summary>
    public UiState Load()
    {
        lock (_gate)
        {
            var state = ToState(AtomicJsonFile.Read(FilePath, SettingsJsonContext.Default.UiStateFile));
            if (_pending.Count == 0) return state;
            var queries = new Dictionary<string, LibraryQuery>(state.Queries);
            foreach (var (key, query) in _pending) queries[key] = query;
            return state with { Queries = queries };
        }
    }

    public LibraryQuery QueryFor(string key) => Load().Queries.GetValueOrDefault(key) ?? LibraryQuery.Default;

    /// <summary>Runs while the window closes, so it first gives queued grid writes a moment to land.</summary>
    public void SaveWindow(WindowPlacement placement)
    {
        Flush(FlushTimeout);
        Update(file => file with { Window = placement });
    }

    /// <summary>Waits up to <paramref name="timeout"/> for the queued grid writes; false if they're still running.</summary>
    public bool Flush(TimeSpan timeout)
    {
        Task tail;
        lock (_gate) tail = _tail;
        return tail.Wait(timeout);
    }

    /// <summary>Remembers a grid's choice at once (<see cref="QueryFor"/> returns it) and writes it in the background,
    /// one write at a time in call order, so a toolbar click never waits on the disk. The task completes when this
    /// write has finished; it never faults.</summary>
    public Task SaveQuery(string key, LibraryQuery query)
    {
        lock (_gate)
        {
            _pending[key] = query;
            return _tail = _tail.ContinueWith(_ =>
            {
                try
                {
                    Update(file =>
                    {
                        var queries = new Dictionary<string, LibraryQueryFile>(file.Queries ?? []) { [key] = ToFile(query) };
                        return file with { Queries = queries };
                    });
                }
                catch (Exception)
                {
                    // A file this version can't read (ReadStrict throws on corrupt JSON): the choice stays in memory
                    // for this session, as a failed write always has.
                    return;
                }
                lock (_gate)
                    if (_pending.TryGetValue(key, out var current) && current == query) _pending.Remove(key);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    private void Update(Func<UiStateFile, UiStateFile> change)
    {
        lock (_gate)
        {
            try
            {
                var current = AtomicJsonFile.ReadStrict(FilePath, SettingsJsonContext.Default.UiStateFile) ?? new UiStateFile(null, null);
                AtomicJsonFile.Write(FilePath, change(current), SettingsJsonContext.Default.UiStateFile);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static UiState ToState(UiStateFile? file) => file is null
        ? UiState.Empty
        : new UiState(file.Window, (file.Queries ?? []).Where(q => q.Value is not null).ToDictionary(q => q.Key, q => ToQuery(q.Value)));

    private static LibraryQuery ToQuery(LibraryQueryFile file) => new(
        Enum.TryParse<LibrarySort>(file.Sort, ignoreCase: false, out var sort) && Enum.IsDefined(sort) ? sort : LibrarySort.Name,
        file.Descending, file.UnwatchedOnly, file.FavoritesOnly);

    private static LibraryQueryFile ToFile(LibraryQuery query) =>
        new(query.Sort.ToString(), query.Descending, query.UnwatchedOnly, query.FavoritesOnly);
}
