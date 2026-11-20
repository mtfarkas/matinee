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
    private readonly Lock _gate = new();

    private string FilePath => Path.Combine(dataDirectory, "ui-state.json");

    public UiState Load()
    {
        lock (_gate) return ToState(AtomicJsonFile.Read(FilePath, SettingsJsonContext.Default.UiStateFile));
    }

    public LibraryQuery QueryFor(string key) => Load().Queries.GetValueOrDefault(key) ?? LibraryQuery.Default;

    public void SaveWindow(WindowPlacement placement) => Update(file => file with { Window = placement });

    public void SaveQuery(string key, LibraryQuery query) => Update(file =>
    {
        var queries = new Dictionary<string, LibraryQueryFile>(file.Queries ?? []) { [key] = ToFile(query) };
        return file with { Queries = queries };
    });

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
        : new UiState(file.Window, (file.Queries ?? []).ToDictionary(q => q.Key, q => ToQuery(q.Value)));

    private static LibraryQuery ToQuery(LibraryQueryFile file) => new(
        Enum.TryParse<LibrarySort>(file.Sort, ignoreCase: false, out var sort) && Enum.IsDefined(sort) ? sort : LibrarySort.Name,
        file.Descending, file.UnwatchedOnly, file.FavoritesOnly);

    private static LibraryQueryFile ToFile(LibraryQuery query) =>
        new(query.Sort.ToString(), query.Descending, query.UnwatchedOnly, query.FavoritesOnly);
}
