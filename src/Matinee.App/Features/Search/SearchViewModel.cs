using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.App.Features.Cards;
using Matinee.App.Features.Shell;
using Matinee.Core;

namespace Matinee.App.Features.Search;

public sealed record SearchGroup(string Title, CardShape Shape, IReadOnlyList<MediaCardViewModel> Items)
{
    public bool IsPoster => Shape == CardShape.Poster;
}

/// <summary>Search as you type: 300 ms after the last keystroke, at least 2 characters, a new keystroke cancels the
/// search in flight. Results are grouped Movies, Shows, Episodes.</summary>
public sealed partial class SearchViewModel(ShellContext context, ShellViewModel shell) : ServerPageViewModel(context)
{
    /// <summary>The view focuses the search box (Ctrl+F while Search is already open).</summary>
    public event Action? FocusRequested;

    public void RequestFocus() => FocusRequested?.Invoke();

    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
    private const int Limit = 40;
    private const int MinimumLength = 2;

    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private ITimer? _timer;
    private CancellationTokenSource? _search;
    private Task? _inFlight;

    public ObservableCollection<SearchGroup> Results { get; } = [];

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    [ObservableProperty]
    public partial bool IsSearching { get; private set; }

    [ObservableProperty]
    public partial bool NoResults { get; private set; }

    protected override Task LoadAsync(CancellationToken ct) => Task.CompletedTask;

    partial void OnQueryChanged(string value)
    {
        _timer?.Dispose();
        _search?.Cancel();
        _search = null;
        var query = value.Trim();
        if (query.Length < MinimumLength)
        {
            Results.Clear();
            NoResults = false;
            IsSearching = false;
            ErrorMessage = null;
            return;
        }

        var search = _search = CancellationTokenSource.CreateLinkedTokenSource(Lifetime);
        _timer = Context.Time.CreateTimer(_ => OnUi(() => _inFlight = RunAsync(query, search.Token)), null, Debounce, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Test hook: the search in flight, if any.</summary>
    internal Task SearchSettled() => _inFlight ?? Task.CompletedTask;

    private async Task RunAsync(string query, CancellationToken ct)
    {
        IsSearching = true;
        ErrorMessage = null;
        try
        {
            await Context.Guard.RunAsync(async () =>
            {
                var items = await Server.SearchAsync(query, Limit, ct);
                if (ct.IsCancellationRequested) return;
                Show(items);
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception e) when (Unreachable(e))
        {
            Results.Clear();
            NoResults = false;
            ErrorMessage = DescribeError(e);
        }
        finally
        {
            if (!ct.IsCancellationRequested) IsSearching = false;
        }
    }

    private void Show(IReadOnlyList<MediaItem> items)
    {
        Results.Clear();
        Add("Movies", CardShape.Poster, items.Where(i => i.Kind == MediaItemKind.Movie));
        Add("Shows", CardShape.Poster, items.Where(i => i.Kind == MediaItemKind.Series));
        Add("Episodes", CardShape.Landscape, items.Where(i => i.Kind == MediaItemKind.Episode));
        NoResults = Results.Count == 0;
    }

    private void Add(string title, CardShape shape, IEnumerable<MediaItem> items)
    {
        var cards = items.Select(i => i.Kind == MediaItemKind.Episode
            ? new MediaCardViewModel(i, shape, shell, subtitle: WhereEpisodeIs(i), title: i.Name)
            : new MediaCardViewModel(i, shape, shell)).ToList();
        if (cards.Count > 0) Results.Add(new SearchGroup(title, shape, cards));
    }

    /// <summary>"Northern Lights · S2 E5": a search can match an episode's own name, so say which show it's from.</summary>
    private static string WhereEpisodeIs(MediaItem episode) => string.Join(" · ", new[]
    {
        episode.SeriesName,
        episode is { SeasonNumber: { } s, EpisodeNumber: { } e } ? $"S{s} E{e}" : null,
    }.Where(p => !string.IsNullOrEmpty(p)));

    private void OnUi(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => action(), null);
    }
}
