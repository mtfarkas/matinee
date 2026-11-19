using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.Core;

namespace Matinee.App.Features.Details;

/// <summary>
/// The audio and subtitle pickers of one item (the details page, the player's track menu). <see cref="Load"/> and
/// <see cref="Show"/> select programmatically; only a user's change to a non-null selection raises <see cref="Picked"/>
/// (a ComboBox being torn down sets null, which isn't a pick; "Off" is <see cref="TrackOption.Off"/>, never null).
/// </summary>
public sealed partial class TrackPicker : ObservableObject
{
    private bool _syncing;

    public ObservableCollection<TrackOption> AudioOptions { get; } = [];
    public ObservableCollection<TrackOption> SubtitleOptions { get; } = [];

    [ObservableProperty] public partial TrackOption? SelectedAudio { get; set; }
    [ObservableProperty] public partial TrackOption? SelectedSubtitle { get; set; }

    /// <summary>The user picked this option: an audio track (<see cref="TrackOption.Audio"/> set), or a subtitle track or
    /// "Off" (it isn't).</summary>
    public event Action<TrackOption>? Picked;

    /// <summary>Fills both lists ("Off" first among the subtitles) for <paramref name="source"/> and selects
    /// <paramref name="picked"/>.</summary>
    public void Load(PlaybackSource source, TrackSelection picked)
    {
        Sync(() =>
        {
            AudioOptions.Clear();
            foreach (var track in source.AudioTracks) AudioOptions.Add(TrackOption.For(track));
            SubtitleOptions.Clear();
            SubtitleOptions.Add(TrackOption.Off);
            foreach (var track in source.SubtitleTracks) SubtitleOptions.Add(TrackOption.For(track));
            SelectedAudio = AudioOptions.FirstOrDefault(o => o.Audio?.Index == picked.AudioIndex);
            SelectedSubtitle = SubtitleFor(picked);
        });
    }

    /// <summary>Selects <paramref name="tracks"/> again: audio keeps its selection when there's no match, subtitles fall
    /// back to "Off".</summary>
    public void Show(TrackSelection tracks)
    {
        Sync(() =>
        {
            SelectedAudio = AudioOptions.FirstOrDefault(o => o.Audio?.Index == tracks.AudioIndex) ?? SelectedAudio;
            SelectedSubtitle = SubtitleFor(tracks);
        });
    }

    private TrackOption SubtitleFor(TrackSelection tracks) =>
        SubtitleOptions.FirstOrDefault(o => o.Subtitle?.Index == tracks.SubtitleIndex) ?? TrackOption.Off;

    private void Sync(Action select)
    {
        _syncing = true;
        try
        {
            select();
        }
        finally
        {
            _syncing = false;
        }
    }

    partial void OnSelectedAudioChanged(TrackOption? value)
    {
        if (!_syncing && value is not null) Picked?.Invoke(value);
    }

    partial void OnSelectedSubtitleChanged(TrackOption? value)
    {
        if (!_syncing && value is not null) Picked?.Invoke(value);
    }
}
