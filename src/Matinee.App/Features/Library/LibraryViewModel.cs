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

/// <summary>A library's items as a virtualized poster grid, sorted by name, paged from the server.</summary>
public sealed partial class LibraryViewModel : ServerPageViewModel
{
    public const double CardWidth = 150, Gap = 16;
    private const double DefaultWidth = 1100;

    private readonly ShellViewModel _shell;
    private readonly Dictionary<int, SlotViewModel> _slots = [];
    private readonly UiContext _ui = UiContext.Capture();
    private int _columns;
    private double _width = DefaultWidth; // last width the view reported; it reports before the data arrives

    public LibraryViewModel(MediaLibrary library, ShellContext context, ShellViewModel shell) : base(context)
    {
        Library = library;
        _shell = shell;
        Items = new PagedItemSource((start, count, ct) => Server.GetLibraryItemsAsync(library, LibraryQuery.Default, start, count, ct), time: context.Time);
        Items.RangeLoaded += (start, count) => OnUi(() => Fill(start, count));
        Items.PageFailed += OnPageFailed;
    }

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>A 401 goes to login (once, via the guard). Anything else: after the retry delay, ask again for the
    /// page's slots that are on screen, so a blip heals itself instead of leaving grey placeholders.</summary>
    private void OnPageFailed(int page, Exception error)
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
            OnUi(() => Refill(page));
        }, null, RetryDelay, Timeout.InfiniteTimeSpan);
    }

    private void Refill(int page)
    {
        if (Lifetime.IsCancellationRequested) return;
        foreach (var slot in _slots.Values.Where(s => s.Card is null && s.Index / Items.PageSize == page).ToList())
            if (Items.Get(slot.Index) is { } item) slot.Card = Card(item);
    }

    public MediaLibrary Library { get; }

    public PagedItemSource Items { get; }

    public ObservableCollection<GridRowViewModel> Rows { get; } = [];

    protected override IEnumerable<MediaCardViewModel> Cards => _slots.Values.Select(s => s.Card).OfType<MediaCardViewModel>();

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        await Items.InitializeAsync(ct);
        IsEmpty = Items.Count == 0;
        _columns = 0;
        Reflow();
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

    private MediaCardViewModel Card(MediaItem item) => new(item, CardShape.Poster, _shell);

    private void OnUi(Action action) => _ui.Run(action);
}
