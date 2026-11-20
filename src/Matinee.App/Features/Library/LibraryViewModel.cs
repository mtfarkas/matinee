using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.App.Features.Cards;
using Matinee.App.Features.Shell;
using Matinee.Core;
using Matinee.App.Diagnostics;
using Matinee.Core.Threading;

namespace Matinee.App.Features.Library;

/// <summary>One grid slot: a card once its page has loaded, a placeholder until then.</summary>
public sealed partial class SlotViewModel(int index) : ObservableObject
{
    public int Index { get; } = index;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoaded))]
    public partial MediaCardViewModel? Card { get; set; }

    public bool IsLoaded => Card is not null;
}

/// <summary>A row of the grid. Its slots are created when the row is first realized on screen.</summary>
public sealed class GridRowViewModel(GridRow row, LibraryViewModel owner)
{
    private IReadOnlyList<SlotViewModel>? _slots;

    public GridRow Row { get; } = row;

    public IReadOnlyList<SlotViewModel> Slots => _slots ??= Enumerable.Range(Row.Start, Row.Count).Select(owner.SlotFor).ToList();
}

/// <summary>One entry of the sort dropdown.</summary>
public sealed record SortOption(LibrarySort Sort, string Label);

/// <summary>A library's or a collection's items as a virtualized poster grid, paged from the server, sorted and
/// filtered by the server as the toolbar says. Each grid remembers its own choice.</summary>
public sealed partial class LibraryViewModel : ServerPageViewModel
{
    public const double CardWidth = 150, Gap = 16;
    private const double DefaultWidth = 1100;

    private readonly ShellViewModel _shell;
    private readonly string _stateKey;
    private readonly Func<LibraryQuery, int, int, CancellationToken, Task<PagedResult<MediaItem>>> _fetch;
    private readonly Dictionary<int, SlotViewModel> _slots = [];
    private readonly UiContext _ui = UiContext.Capture();
    private CancellationTokenSource? _queryLifetime;
    private bool _restoring;
    private int _columns;
    private double _width = DefaultWidth; // last width the view reported; it reports before the data arrives

    public LibraryViewModel(MediaLibrary library, ShellContext context, ShellViewModel shell)
        : this(library.Name, library.Id,
            (query, start, count, ct) => context.Server.GetLibraryItemsAsync(library, query, start, count, ct), context, shell)
    {
    }

    public LibraryViewModel(string title, string stateKey,
        Func<LibraryQuery, int, int, CancellationToken, Task<PagedResult<MediaItem>>> fetch, ShellContext context, ShellViewModel shell)
        : base(context)
    {
        Title = title;
        _stateKey = stateKey;
        _fetch = fetch;
        _shell = shell;
        var saved = context.UiState.QueryFor(stateKey);
        _restoring = true;
        Sort = saved.Sort;
        Descending = saved.Descending;
        UnwatchedOnly = saved.UnwatchedOnly;
        FavoritesOnly = saved.FavoritesOnly;
        _restoring = false;
        Items = NewSource();
    }

    /// <summary>A collection's members, mixed movies and shows.</summary>
    public static LibraryViewModel ForCollection(MediaItem collection, ShellContext context, ShellViewModel shell) =>
        new(collection.Name, collection.Id,
            (query, start, count, ct) => context.Server.GetCollectionItemsAsync(collection.Id, query, start, count, ct), context, shell)
        {
            Collection = collection,
            UserState = new ItemUserState(context, collection),
        };

    public string Title { get; }

    /// <summary>The collection this page shows, or null for a library.</summary>
    public MediaItem? Collection { get; private init; }

    /// <summary>A collection's heart (it has no watched button); null for a library.</summary>
    public ItemUserState? UserState { get; private init; }

    /// <summary>Changes since the current query's pages were fetched, by item: a card made later (a slot realized while
    /// scrolling) is built from the page cache, which still has the old state.</summary>
    private readonly Dictionary<string, Core.UserData.UserDataChange> _changes = [];

    protected override void OnUserDataChanged(Core.UserData.UserDataChange change)
    {
        UserState?.Apply(change);
        _changes[change.ItemId] = _changes.TryGetValue(change.ItemId, out var earlier)
            ? new Core.UserData.UserDataChange(change.ItemId, change.Played ?? earlier.Played, change.IsFavorite ?? earlier.IsFavorite)
            : change;
    }

    public static IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new(LibrarySort.Name, "Name"),
        new(LibrarySort.DateAdded, "Date added"),
        new(LibrarySort.ReleaseDate, "Release date"),
        new(LibrarySort.Rating, "Rating"),
        new(LibrarySort.Runtime, "Runtime"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedSortOption))]
    public partial LibrarySort Sort { get; set; }

    /// <summary>The dropdown's entry for <see cref="Sort"/> (bound as the selected item, so no reflection binding is
    /// needed to pick a value out of it).</summary>
    public SortOption SelectedSortOption
    {
        get => SortOptions.First(o => o.Sort == Sort);
        set
        {
            if (value is not null) Sort = value.Sort;
        }
    }

    [ObservableProperty]
    public partial bool Descending { get; set; }

    [ObservableProperty]
    public partial bool UnwatchedOnly { get; set; }

    [ObservableProperty]
    public partial bool FavoritesOnly { get; set; }

    public LibraryQuery Query => new(Sort, Descending, UnwatchedOnly, FavoritesOnly);

    partial void OnSortChanged(LibrarySort value)
    {
        if (_restoring) return;
        _restoring = true;
        Descending = LibraryQuery.DefaultDescending(value);
        _restoring = false;
        QueryChanged();
    }

    partial void OnDescendingChanged(bool value) => QueryChanged();
    partial void OnUnwatchedOnlyChanged(bool value) => QueryChanged();
    partial void OnFavoritesOnlyChanged(bool value) => QueryChanged();

    private void QueryChanged()
    {
        if (_restoring) return;
        Context.UiState.SaveQuery(_stateKey, Query);
        OnPropertyChanged(nameof(EmptyMessage));
        _fromTop = true; // a different list: its old scroll position means nothing
        ReloadAsync().Forget();
    }

    public string EmptyMessage => (UnwatchedOnly, FavoritesOnly) switch
    {
        (true, true) => "No unwatched favorites here.",
        (true, false) => "Nothing unwatched here.",
        (false, true) => "No favorites here.",
        _ => Collection is null ? "This library is empty." : "This collection is empty.",
    };

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>A 401 goes to login (once, via the guard). Anything else: after the retry delay, ask again for the
    /// page's slots that are on screen, so a blip heals itself instead of leaving grey placeholders.</summary>
    private void OnPageFailed(PagedItemSource source, int page, Exception error)
    {
        if (error is Jellyfin.AuthExpiredException)
        {
            Context.Guard.RunAsync(() => Task.FromException(error)).Forget();
            return;
        }
        ITimer? timer = null;
        timer = Context.Time.CreateTimer(_ =>
        {
            timer?.Dispose();
            OnUi(() => Refill(source, page));
        }, null, RetryDelay, Timeout.InfiniteTimeSpan);
    }

    private void Refill(PagedItemSource source, int page)
    {
        if (Lifetime.IsCancellationRequested || source != Items) return;
        foreach (var slot in _slots.Values.Where(s => s.Card is null && s.Index / Items.PageSize == page).ToList())
            if (Items.Get(slot.Index) is { } item) slot.Card = Card(item);
    }

    /// <summary>The current query's items. A new query gets a new source; pages of an older one are ignored.</summary>
    public PagedItemSource Items { get; private set; }

    public ObservableCollection<GridRowViewModel> Rows { get; } = [];

    protected override IEnumerable<MediaCardViewModel> Cards => _slots.Values.Select(s => s.Card).OfType<MediaCardViewModel>();

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>The grid's vertical scroll position, as the view last reported it.</summary>
    public double ScrollOffset { get; set; }

    /// <summary>Raised after a reload of the same list (Retry, Refresh, the reload after playback) with the position to
    /// scroll back to, so a refresh doesn't send the user back to the top.</summary>
    public event Action<double>? RestoreScroll;

    private bool _fromTop;

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var restoreTo = _fromTop ? 0 : ScrollOffset;
        _fromTop = false;
        if (_queryLifetime is { } previous)
        {
            previous.Cancel();
            previous.Dispose(); // drops its registration on the page token
        }
        _queryLifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var source = Items = NewSource();
        _changes.Clear(); // the new source fetches fresh state
        _slots.Clear();
        Rows.Clear();
        _columns = 0;
        IsEmpty = false;
        try
        {
            await source.InitializeAsync(_queryLifetime.Token);
        }
        catch (Exception) when (source != Items)
        {
            return; // superseded: its cancellation or late failure must not show over the newer grid
        }
        if (source != Items) return; // a newer query took over while this one loaded
        IsEmpty = source.Count == 0;
        Reflow();
        if (restoreTo > 0 && !IsEmpty) RestoreScroll?.Invoke(restoreTo);
    }

    private PagedItemSource NewSource()
    {
        var query = Query;
        PagedItemSource? source = null;
        source = new PagedItemSource((start, count, c) => _fetch(query, start, count, c), time: Context.Time);
        source.RangeLoaded += (start, count) => OnUi(() =>
        {
            if (source == Items) Fill(start, count);
        });
        source.PageFailed += (page, error) => OnPageFailed(source, page, error);
        return source;
    }

    /// <summary>Re-flows rows when the number of columns changes.</summary>
    public void OnViewportWidthChanged(double width)
    {
        _width = width;
        Reflow();
    }

    private void Reflow()
    {
        if (Items.Count == 0) return;
        var columns = GridRows.Columns(_width, CardWidth, Gap);
        if (columns == _columns) return;
        _columns = columns;
        Rows.Clear();
        foreach (var row in GridRows.Build(Items.Count, columns)) Rows.Add(new GridRowViewModel(row, this));
    }

    internal SlotViewModel SlotFor(int index)
    {
        if (!_slots.TryGetValue(index, out var slot))
        {
            slot = new SlotViewModel(index);
            _slots[index] = slot;
        }
        if (slot.Card is null && Items.Get(index) is { } item) slot.Card = Card(item);
        return slot;
    }

    private void Fill(int start, int count)
    {
        for (var i = start; i < start + count; i++)
            if (_slots.TryGetValue(i, out var slot) && slot.Card is null && Items.Get(i) is { } item)
                slot.Card = Card(item);
    }

    private MediaCardViewModel Card(MediaItem item)
    {
        var card = new MediaCardViewModel(item, CardShape.Poster, _shell);
        if (_changes.TryGetValue(item.Id, out var change)) card.Apply(change);
        return card;
    }

    private void OnUi(Action action) => _ui.Run(action);

    protected override void OnPageClosed()
    {
        _queryLifetime?.Dispose();
        _queryLifetime = null;
    }
}
