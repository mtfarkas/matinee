using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Matinee.App.Features.Shell;
using Matinee.App.Formatting;
using Matinee.Core;
using Matinee.Core.Playback;

namespace Matinee.App.Features.Details;

/// <summary>
/// A movie or episode: meta line, overview, audio and subtitle pickers (preselected from the series' memory or the
/// global defaults), and Resume / Start over. Changing a picker for an episode updates its series' memory; for a
/// movie the pick applies to this play only.
/// </summary>
public sealed partial class DetailsViewModel : ServerPageViewModel
{
    private PlaybackSource? _source;

    private readonly Cards.ICardActions? _actions;
    private readonly ShellViewModel? _shell;

    public DetailsViewModel(MediaItem item, ShellContext context, Cards.ICardActions? actions = null, ShellViewModel? shell = null)
        : base(context)
    {
        Item = item;
        _actions = actions;
        _shell = shell;
        Tracks.Picked += _ => Remember();
        UserState = new ItemUserState(context, item);
    }

    public MediaItem Item { get; private set; }

    /// <summary>The watched and favorite buttons.</summary>
    public ItemUserState UserState { get; }

    protected override void OnUserDataChanged(Core.UserData.UserDataChange change) => UserState.Apply(change);

    /// <summary>The audio and subtitle pickers, preselected from the series' memory or the global defaults.</summary>
    public TrackPicker Tracks { get; } = new();

    [ObservableProperty]
    public partial MediaItemDetails? Details { get; private set; }

    [ObservableProperty]
    public partial string Meta { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResume))]
    public partial string? ResumeLabel { get; private set; }

    public bool HasResume => ResumeLabel is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand), nameof(ResumeCommand), nameof(StartOverCommand))]
    public partial bool CanPlay { get; private set; }

    [ObservableProperty]
    public partial string? UnplayableMessage { get; private set; }

    public string Title => Item.Name;

    public string? Subtitle => Item.Kind == MediaItemKind.Episode ? Labels.SeriesAndCode(Item) : null;

    private bool IsEpisode => Item.Kind == MediaItemKind.Episode;

    /// <summary>Episodes: the show's name, a link to its page ("Dragon Ball › Season 2 · S2 E5").</summary>
    public string? SeriesName => IsEpisode ? Item.SeriesName : null;

    /// <summary>Episodes: the season, a link to its page.</summary>
    public string? SeasonLabel => IsEpisode && Item.SeasonId is not null
        ? Item.SeasonName ?? (Item.SeasonNumber is { } n ? $"Season {n}" : "Season")
        : null;

    public string? EpisodeCode => IsEpisode ? Labels.EpisodeCode(Item) : null;

    public bool HasEpisodeCode => EpisodeCode is not null;

    public bool HasSeriesLink => IsEpisode && Item.SeriesId is not null;

    public bool HasSeasonLink => HasSeriesLink && Item.SeasonId is not null;

    /// <summary>The line above the title when there are no links to show it with.</summary>
    public string? PlainSubtitle => HasSeriesLink ? null : Subtitle;

    [RelayCommand]
    private void OpenSeries()
    {
        if (HasSeriesLink) _shell?.OpenSeries(Item.SeriesId!, Item.SeriesName);
    }

    [RelayCommand]
    private Task OpenSeasonAsync() => HasSeasonLink && _shell is { } shell ? shell.OpenSeasonAsync(Item) : Task.CompletedTask;

    public ImageRef? Backdrop => Details?.Item.Backdrop ?? Item.Backdrop;

    /// <summary>The collections holding this movie ("Part of: …"), filled after the page loads.</summary>
    public ObservableCollection<MediaItem> PartOf { get; } = [];

    public bool HasPartOf => PartOf.Count > 0;

    /// <summary>The fill of <see cref="PartOf"/> started by the last load, if any (tests await it).</summary>
    internal Task? PendingPartOf { get; private set; }

    [RelayCommand]
    private void OpenCollection(MediaItem collection) => _actions?.Open(collection);

    /// <summary>The track-memory save started by the last picker change, if any (tests await it).</summary>
    internal Task? PendingSave { get; private set; }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var details = await Server.GetItemDetailsAsync(Item.Id, ct);
        Details = details;
        Item = details.Item;
        UserState.Reset(Item);
        foreach (var name in new[] { nameof(Title), nameof(Subtitle), nameof(SeriesName), nameof(SeasonLabel), nameof(EpisodeCode),
                     nameof(HasEpisodeCode), nameof(HasSeriesLink), nameof(HasSeasonLink), nameof(PlainSubtitle) })
            OnPropertyChanged(name);
        _source = details.Source;
        OnPropertyChanged(nameof(Backdrop));
        Meta = string.Join(" · ", new[]
        {
            details.Year?.ToString(),
            Labels.Runtime(details.Item.Runtime),
            details.OfficialRating,
            Labels.Bitrate(details.Source?.Bitrate),
        }.Where(p => !string.IsNullOrEmpty(p)));
        ResumeLabel = Item.ResumePosition is { } resume && resume > TimeSpan.Zero ? $"Resume from {Labels.Position(resume)}" : null;

        if (Item.Kind == MediaItemKind.Movie)
            PendingPartOf = CollectionLinks.FillAsync(Context, Item.Id, PartOf, () => OnPropertyChanged(nameof(HasPartOf)), ct);

        CanPlay = _source is not null;
        UnplayableMessage = CanPlay ? null : "This item has no playable file.";
        if (_source is null) return;

        Tracks.Load(_source, Context.Planner.Plan(Item, _source, ResumeChoice.Resume).Tracks);
    }

    /// <summary>Episodes: the pick becomes the series' preference (by language) so the next episode uses it.</summary>
    private void Remember()
    {
        if (Item.SeriesKey() is not { } seriesId) return;
        Context.TrackMemory.RememberPick(seriesId, Tracks.SelectedAudio?.Audio, Tracks.SelectedSubtitle?.Subtitle);
        PendingSave = Context.TrackMemory.TrySaveAsync();
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private Task ResumeAsync() => LaunchAsync(ResumeChoice.Resume);

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private Task StartOverAsync() => LaunchAsync(ResumeChoice.StartOver);

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private Task PlayAsync() => LaunchAsync(ResumeChoice.StartOver);

    private async Task LaunchAsync(ResumeChoice choice)
    {
        if (_source is null) return;
        var request = Context.Planner.Plan(Item, _source, choice) with
        {
            Tracks = new TrackSelection(Tracks.SelectedAudio?.Audio?.Index, Tracks.SelectedSubtitle?.Subtitle?.Index),
        };
        await Context.Launcher.LaunchAsync(request, Lifetime);
    }
}
