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
    MediaItem? series = null) : ServerPageViewModel(context)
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

    protected override IEnumerable<MediaCardViewModel> Cards => Episodes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextToWatch))]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial MediaItem? NextToWatch { get; private set; }

    public bool HasNextToWatch => NextToWatch is not null;

    [ObservableProperty]
    public partial bool HasNoEpisodes { get; private set; }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var episodes = (await seriesEpisodes(ct))
            .Where(e => e.SeasonNumber == Season.SeasonNumber)
            .OrderBy(e => e.EpisodeNumber is null)
            .ThenBy(e => e.EpisodeNumber)
            .ToList();

        Episodes.Clear();
        foreach (var episode in episodes)
        {
            Episodes.Add(new MediaCardViewModel(episode, CardShape.Landscape, shell, Labels.TimeLeft(episode), Labels.NumberAndName(episode)));
        }
        NextToWatch = episodes.FirstOrDefault(e => !e.Played);
        HasNoEpisodes = episodes.Count == 0;
    }

    [RelayCommand(CanExecute = nameof(HasNextToWatch))]
    private Task ContinueAsync() => NextToWatch is { } next ? shell.PlayAsync(next) : Task.CompletedTask;
}
