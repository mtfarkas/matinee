using Matinee.Core.Tracks;

namespace Matinee.Core.Tests;

public class TrackPreferencesTests
{
    private static readonly AudioTrack Jpn = new(1, "jpn", null, true);
    private static readonly SubtitleTrack EngFull = new(3, "eng", null, false, false, false, null);
    private static readonly SubtitleTrack EngForced = new(4, "eng", null, false, true, false, null);
    private static readonly TrackPreference Previous = new("ger", SubtitleMode.Full, "hun");

    [Fact]
    public void FromPickFullSubtitleIsFull() =>
        Assert.Equal(new TrackPreference("jpn", SubtitleMode.Full, "eng"), TrackPreferences.FromPick(Jpn, EngFull, Previous));

    [Fact]
    public void FromPickForcedSubtitleIsForcedOnly() =>
        Assert.Equal(new TrackPreference("jpn", SubtitleMode.ForcedOnly, "eng"), TrackPreferences.FromPick(Jpn, EngForced, null));

    [Fact]
    public void FromPickNoSubtitleIsOffAndKeepsLanguage() =>
        Assert.Equal(new TrackPreference("jpn", SubtitleMode.Off, "hun"), TrackPreferences.FromPick(Jpn, null, Previous));

    [Fact]
    public void FromPickNullAudioKeepsPreviousAudio() =>
        Assert.Equal(new TrackPreference("ger", SubtitleMode.Full, "eng"), TrackPreferences.FromPick(null, EngFull, Previous));

    [Fact]
    public void FromPickStoresTheSubtitleStreamTitle()
    {
        var basic = new SubtitleTrack(5, "eng", "Basic Subtitles [iKaos] - English - SUBRIP", false, false, false, null, "Basic Subtitles [iKaos]");

        Assert.Equal(new TrackPreference("jpn", SubtitleMode.Full, "eng", "Basic Subtitles [iKaos]"), TrackPreferences.FromPick(Jpn, basic, null));
    }

    [Fact]
    public void FromPickFallsBackToDisplayTitleWhenNoStreamTitle() =>
        Assert.Equal("English", TrackPreferences.FromPick(Jpn, EngFull with { Title = "English" }, null).SubtitleTitle);

    [Fact]
    public void FromPickOffKeepsThePreviousTitle()
    {
        var previous = new TrackPreference("jpn", SubtitleMode.Full, "eng", "Basic Subtitles [iKaos]");

        Assert.Equal("Basic Subtitles [iKaos]", TrackPreferences.FromPick(Jpn, null, previous).SubtitleTitle);
    }

    [Fact]
    public void FromPickUndeterminedLanguageStoredAsNull()
    {
        var undAudio = new AudioTrack(1, "und", null, true);
        var undSub = new SubtitleTrack(3, "und", null, false, false, false, null);

        Assert.Equal(new TrackPreference(null, SubtitleMode.Full, null), TrackPreferences.FromPick(undAudio, undSub, Previous));
    }
}
