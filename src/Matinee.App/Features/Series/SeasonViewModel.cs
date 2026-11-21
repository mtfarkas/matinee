using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Matinee.App.Features.Cards;
using Matinee.App.Features.Shell;
using Matinee.App.Formatting;
using Matinee.Core;

namespace Matinee.App.Features.Series;

/// <summary>One season's episodes in order, with "Continue" on the first one not yet watched.</summary>
public sealed partial class SeasonViewModel(
    MediaItem season,
    ShellContext context,
    ShellViewModel shell,
    Func<CancellationToken, Task<IReadOnlyList<MediaItem>>> seriesEpisodes,
    MediaItem? series = null,
    Func<CancellationToken, Task<IReadOnlyList<MediaItem>>>? seriesSeasons = null) : ServerPageViewModel(context), ICardActions
{
    public MediaItem Season { get; } = season;

    /// <summary>The watched (every episode) and favorite buttons.</summary>
    public ItemUserState UserState { get; } = new(context, season);

    /// <summary>Marking the season watched marks every episode in it (the server does the same), so its cards and the
    /// Continue button follow.</summary>
    protected override void OnUserDataChanged(Core.UserData.UserDataChange change)
    {
        UserState.Apply(change);
        if (change.ItemId != Season.Id || change.Played is not { } played) return;
        foreach (var card in Episodes) card.Apply(new Core.UserData.UserDataChange(card.Item.Id, played, null));
        NextToWatch = Episodes.FirstOrDefault(c => !c.Played)?.Item;
    }

    public string SeriesName => series?.Name ?? Season.SeriesName ?? "";

    /// <summary>The show's name above the season title links back to the show.</summary>
    public bool HasSeriesLink => Season.SeriesId is not null;

    [RelayCommand]
    private void OpenSeries()
    {
        if (Season.SeriesId is { } id) shell.OpenSeries(id, SeriesName);
    }

    public ImageRef? Backdrop => series?.Backdrop ?? Season.Backdrop;

    public ObservableCollection<MediaCardViewModel> Episodes { get; } = [];

    /// <summary>Every season of the show, as a row on the page; the current one is marked and scrolled to.</summary>
    public ObservableCollection<MediaCardViewModel> SiblingSeasons { get; } = [];

    [ObservableProperty]
    public partial int? CurrentSeasonIndex { get; private set; }

    [ObservableProperty]
    public partial bool HasSiblingSeasons { get; private set; }

    protected override IEnumerable<MediaCardViewModel> Cards => Episodes.Concat(SiblingSeasons);

    void ICardActions.Open(MediaItem item)
    {
        if (item.Id == Season.Id) return; // already here
        if (item.Kind == MediaItemKind.Season) shell.Pages.Push(new SeasonViewModel(item, Context, shell, seriesEpisodes, series, seriesSeasons));
        else shell.Open(item);
    }

    Task ICardActions.PlayAsync(MediaItem item) => shell.PlayAsync(item);
    Task ICardActions.SetPlayedAsync(MediaItem item, bool played) => shell.SetPlayedAsync(item, played);
    Task ICardActions.SetFavoriteAsync(MediaItem item, bool favorite) => shell.SetFavoriteAsync(item, favorite);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextToWatch))]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial MediaItem? NextToWatch { get; private set; }

    public bool HasNextToWatch => NextToWatch is not null;

    [ObservableProperty]
    public partial bool HasNoEpisodes { get; private set; }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var allEpisodes = await seriesEpisodes(ct);
        var episodes = SeasonEpisodes.Order(allEpisodes.Where(e => e.SeasonNumber == Season.SeasonNumber));

        Episodes.Clear();
        foreach (var episode in episodes)
        {
            Episodes.Add(new MediaCardViewModel(episode, CardShape.Landscape, shell, Labels.TimeLeft(episode), Labels.NumberAndName(episode)));
        }
        NextToWatch = episodes.FirstOrDefault(e => !e.Played);
        HasNoEpisodes = episodes.Count == 0;

        await FillSiblingSeasonsAsync(allEpisodes, ct);
    }

    /// <summary>The seasons row is extra: any failure other than cancelling the page's load just hides it.</summary>
    private async Task FillSiblingSeasonsAsync(IReadOnlyList<MediaItem> allEpisodes, CancellationToken ct)
    {
        SiblingSeasons.Clear();
        CurrentSeasonIndex = null;
        HasSiblingSeasons = false;
        try
        {
            IReadOnlyList<MediaItem> seasons;
            if (seriesSeasons is not null) seasons = await seriesSeasons(ct);
            else if (Season.SeriesId is { } seriesId) seasons = await Server.GetSeasonsAsync(seriesId, ct);
            else return;

            foreach (var other in seasons)
            {
                var count = allEpisodes.Count(e => e.SeasonNumber == other.SeasonNumber);
                SiblingSeasons.Add(new MediaCardViewModel(other, CardShape.Poster, this, Labels.EpisodeCount(count),
                    isCurrent: other.Id == Season.Id));
            }
            HasSiblingSeasons = SiblingSeasons.Count >= 2;
            var current = seasons.ToList().FindIndex(x => x.Id == Season.Id);
            CurrentSeasonIndex = current >= 0 ? current : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is not Jellyfin.AuthExpiredException) // an expired login must still reach the session guard
        {
            SiblingSeasons.Clear();
            CurrentSeasonIndex = null;
            HasSiblingSeasons = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasNextToWatch))]
    private Task ContinueAsync() => NextToWatch is { } next ? shell.PlayAsync(next) : Task.CompletedTask;
}
