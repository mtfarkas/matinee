using Matinee.App.Features.Details;
using Matinee.Core;

namespace Matinee.App.Tests;

public class TrackPickerTests
{
    private static readonly AudioTrack English = new(1, "eng", "English", true);
    private static readonly AudioTrack Japanese = new(2, "jpn", "Japanese", false);
    private static readonly SubtitleTrack Subs = new(3, "eng", "English", false, false, false, null, null);

    private static PlaybackSource Source() => new("i", "ms", new Uri("http://fake/stream"), new Dictionary<string, string>(),
        null, TimeSpan.FromMinutes(44), [English, Japanese], [Subs], []);

    private static (TrackPicker Picker, List<TrackOption> Picks) Loaded(TrackSelection picked)
    {
        var picker = new TrackPicker();
        var picks = new List<TrackOption>();
        picker.Picked += picks.Add;
        picker.Load(Source(), picked);
        return (picker, picks);
    }

    [Fact]
    public void LoadSelectsWithoutRaisingPicked()
    {
        var (picker, picks) = Loaded(new TrackSelection(2, 3));
        Assert.Equal(["English", "Japanese"], picker.AudioOptions.Select(o => o.Label));
        Assert.Equal([TrackOption.Off.Label, "English"], picker.SubtitleOptions.Select(o => o.Label));
        Assert.Same(Japanese, picker.SelectedAudio?.Audio);
        Assert.Same(Subs, picker.SelectedSubtitle?.Subtitle);
        Assert.Empty(picks);
    }

    [Fact]
    public void SubtitleWithoutIndexSelectsOff() => Assert.Same(TrackOption.Off, Loaded(new TrackSelection(1, null)).Picker.SelectedSubtitle);

    [Fact]
    public void UserChangeRaisesPicked()
    {
        var (picker, picks) = Loaded(new TrackSelection(1, null));
        picker.SelectedAudio = picker.AudioOptions[1];
        picker.SelectedSubtitle = picker.SubtitleOptions[1];
        Assert.Equal([picker.AudioOptions[1], picker.SubtitleOptions[1]], picks);
    }

    [Fact]
    public void NullSelectionIsNotAPick()
    {
        var (picker, picks) = Loaded(new TrackSelection(1, 3));
        picker.SelectedAudio = null;
        picker.SelectedSubtitle = null;
        Assert.Empty(picks);
    }

    [Fact]
    public void ShowReselectsWithoutRaisingPicked()
    {
        var (picker, picks) = Loaded(new TrackSelection(1, null));
        picker.Show(new TrackSelection(2, 3));
        Assert.Same(Japanese, picker.SelectedAudio?.Audio);
        Assert.Same(Subs, picker.SelectedSubtitle?.Subtitle);
        Assert.Empty(picks);
    }

    [Fact]
    public void ShowKeepsAudioWhenNoMatch()
    {
        var (picker, _) = Loaded(new TrackSelection(2, 3));
        picker.Show(new TrackSelection(99, null));
        Assert.Same(Japanese, picker.SelectedAudio?.Audio);
        Assert.Same(TrackOption.Off, picker.SelectedSubtitle);
    }
}
