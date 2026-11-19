using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Matinee.App.Features.Shell;
using Matinee.App.Formatting;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Tracks;

namespace Matinee.App.Features.Details;

/// <summary>
/// A movie or episode: meta line, overview, audio and subtitle pickers (preselected from the series' memory or the
/// global defaults), and Resume / Start over. Changing a picker for an episode updates its series' memory; for a
/// movie the pick applies to this play only.
/// </summary>
public sealed partial class DetailsViewModel : ServerPageViewModel
{
    private PlaybackSource? _source;

    public DetailsViewModel(MediaItem item, ShellContext context) : base(context)
    {
        Item = item;
        Tracks.Picked += _ => Remember();
    }

    public MediaItem Item { get; private set; }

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

    public ImageRef? Backdrop => Details?.Item.Backdrop ?? Item.Backdrop;

    /// <summary>The track-memory save started by the last picker change, if any (tests await it).</summary>
    internal Task? PendingSave { get; private set; }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var details = await Server.GetItemDetailsAsync(Item.Id, ct);
        Details = details;
        Item = details.Item;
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

        CanPlay = _source is not null;
        UnplayableMessage = CanPlay ? null : "This item has no playable file.";
        if (_source is null) return;

        Tracks.Load(_source, Context.Planner.Plan(Item, _source, ResumeChoice.Resume).Tracks);
    }

    /// <summary>Episodes: the pick becomes the series' preference (by language) so the next episode uses it.</summary>
    private void Remember()
    {
        if (Item is not { Kind: MediaItemKind.Episode, SeriesId: { Length: > 0 } seriesId }) return;
        var memory = Context.TrackMemory;
        memory.Set(seriesId, TrackPreferences.FromPick(Tracks.SelectedAudio?.Audio, Tracks.SelectedSubtitle?.Subtitle, memory.Get(seriesId)));
        PendingSave = SaveQuietly(memory);
    }

    private static async Task SaveQuietly(TrackMemoryStore memory)
    {
        try
        {
            await memory.SaveAsync(CancellationToken.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept in memory for this run; the next change saves again.
        }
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
