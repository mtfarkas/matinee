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

/// <summary>The filter fields are null in files written before filters existed.</summary>
internal sealed record LibraryQueryFile(string? Sort, bool Descending, bool UnwatchedOnly, bool FavoritesOnly,
    List<string?>? Genres = null, List<string?>? OfficialRatings = null, int? YearFrom = null, int? YearTo = null);

/// <summary>
/// <c>ui-state.json</c> in the data directory. Reads are lenient (missing or corrupt = empty); a write that fails is
/// dropped, because remembering a window position must never break closing the window.
/// </summary>
public sealed class UiStateStore(string dataDirectory)
{
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    // Saved, maybe not yet on disk. The number is the save's place in the queue: only that save's own write may clear it.
    private readonly Dictionary<string, (LibraryQuery Query, long Save)> _pending = [];
    private long _saves;
    private Task _tail = Task.CompletedTask; // the last queued write

    /// <summary>Test hook: runs on the write queue just before each grid choice is written.</summary>
    internal Action? BeforeQueryWrite { get; set; }

    private string FilePath => Path.Combine(dataDirectory, "ui-state.json");

    /// <summary>What's on disk, with queued grid choices laid over it.</summary>
    public UiState Load()
    {
        lock (_gate)
        {
            var state = ToState(AtomicJsonFile.Read(FilePath, SettingsJsonContext.Default.UiStateFile));
            if (_pending.Count == 0) return state;
            var queries = new Dictionary<string, LibraryQuery>(state.Queries);
            foreach (var (key, (query, _)) in _pending) queries[key] = query;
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
    /// one write at a time in call order, so a toolbar click never waits on the disk. A write that fails leaves the
    /// choice in memory for the rest of the session. The task completes when this write has finished; it never
    /// faults.</summary>
    public Task SaveQuery(string key, LibraryQuery query)
    {
        lock (_gate)
        {
            var save = ++_saves;
            _pending[key] = (query, save);
            return _tail = _tail.ContinueWith(_ =>
            {
                BeforeQueryWrite?.Invoke();
                bool written;
                try
                {
                    written = Update(file =>
                    {
                        var queries = new Dictionary<string, LibraryQueryFile>(file.Queries ?? []) { [key] = ToFile(query) };
                        return file with { Queries = queries };
                    });
                }
                catch (Exception)
                {
                    written = false; // never fault the queue
                }
                lock (_gate)
                    if (written && _pending.TryGetValue(key, out var current) && current.Save == save) _pending.Remove(key);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    /// <summary>False when the file couldn't be read or written (the failure is swallowed).</summary>
    private bool Update(Func<UiStateFile, UiStateFile> change)
    {
        lock (_gate)
        {
            try
            {
                var current = AtomicJsonFile.ReadStrict(FilePath, SettingsJsonContext.Default.UiStateFile) ?? new UiStateFile(null, null);
                AtomicJsonFile.Write(FilePath, change(current), SettingsJsonContext.Default.UiStateFile);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    private static UiState ToState(UiStateFile? file) => file is null
        ? UiState.Empty
        : new UiState(file.Window, (file.Queries ?? []).Where(q => q.Value is not null).ToDictionary(q => q.Key, q => ToQuery(q.Value)));

    private static LibraryQuery ToQuery(LibraryQueryFile file) => new(
        Enum.TryParse<LibrarySort>(file.Sort, ignoreCase: false, out var sort) && Enum.IsDefined(sort) ? sort : LibrarySort.Name,
        file.Descending, file.UnwatchedOnly, file.FavoritesOnly)
    {
        Genres = Names(file.Genres),
        OfficialRatings = Names(file.OfficialRatings),
        Years = file is { YearFrom: { } from, YearTo: { } to } && from <= to ? new YearRange(from, to) : null,
    };

    private static List<string> Names(List<string?>? names) =>
        (names ?? []).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).Distinct().ToList();

    private static LibraryQueryFile ToFile(LibraryQuery query) =>
        new(query.Sort.ToString(), query.Descending, query.UnwatchedOnly, query.FavoritesOnly,
            query.Genres.Count == 0 ? null : [.. query.Genres], query.OfficialRatings.Count == 0 ? null : [.. query.OfficialRatings],
            query.Years?.From, query.Years?.To);
}
