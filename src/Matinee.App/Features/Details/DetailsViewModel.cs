using System.Collections.ObjectModel;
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
public sealed partial class DetailsViewModel(MediaItem item, ShellContext context) : ServerPageViewModel(context)
{
    private PlaybackSource? _source;
    private bool _preselecting;

    public MediaItem Item { get; private set; } = item;

    public ObservableCollection<TrackOption> AudioOptions { get; } = [];
    public ObservableCollection<TrackOption> SubtitleOptions { get; } = [];

    [ObservableProperty]
    public partial MediaItemDetails? Details { get; private set; }

    [ObservableProperty]
    public partial string Meta { get; private set; } = "";

    [ObservableProperty]
    public partial TrackOption? SelectedAudio { get; set; }

    [ObservableProperty]
    public partial TrackOption? SelectedSubtitle { get; set; }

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

    public string? Subtitle => Item.Kind == MediaItemKind.Episode
        ? string.Join(" · ", new[] { Item.SeriesName, Item is { SeasonNumber: { } s, EpisodeNumber: { } e } ? $"S{s} E{e}" : null }
            .Where(p => !string.IsNullOrEmpty(p)))
        : null;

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

        _preselecting = true;
        try
        {
            AudioOptions.Clear();
            foreach (var track in _source.AudioTracks) AudioOptions.Add(TrackOption.For(track));
            SubtitleOptions.Clear();
            SubtitleOptions.Add(TrackOption.Off);
            foreach (var track in _source.SubtitleTracks) SubtitleOptions.Add(TrackOption.For(track));

            var picked = Context.Planner.Plan(Item, _source, ResumeChoice.Resume).Tracks;
            SelectedAudio = AudioOptions.FirstOrDefault(o => o.Audio?.Index == picked.AudioIndex);
            SelectedSubtitle = SubtitleOptions.FirstOrDefault(o => o.Subtitle?.Index == picked.SubtitleIndex) ?? TrackOption.Off;
        }
        finally
        {
            _preselecting = false;
        }
    }

    // A ComboBox being torn down (the page leaving) sets its selection to null: that isn't a pick. "Off" is
    // TrackOption.Off, never null.
    partial void OnSelectedAudioChanged(TrackOption? value)
    {
        if (value is not null) Remember();
    }

    partial void OnSelectedSubtitleChanged(TrackOption? value)
    {
        if (value is not null) Remember();
    }

    /// <summary>Episodes: the pick becomes the series' preference (by language) so the next episode uses it.</summary>
    private void Remember()
    {
        if (_preselecting || Item is not { Kind: MediaItemKind.Episode, SeriesId: { Length: > 0 } seriesId }) return;
        var memory = Context.TrackMemory;
        memory.Set(seriesId, TrackPreferences.FromPick(SelectedAudio?.Audio, SelectedSubtitle?.Subtitle, memory.Get(seriesId)));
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
            Tracks = new TrackSelection(SelectedAudio?.Audio?.Index, SelectedSubtitle?.Subtitle?.Index),
        };
        await Context.Launcher.LaunchAsync(request, Lifetime);
    }
}
