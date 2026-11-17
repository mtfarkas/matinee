using Matinee.Core.Tracks;

namespace Matinee.Core.Tests;

public class TrackSelectorTests
{
    private static AudioTrack A(int index, string lang, bool isDefault = false) => new(index, lang, null, isDefault);

    private static SubtitleTrack S(int index, string lang, bool forced = false, bool isDefault = false) =>
        new(index, lang, null, isDefault, forced, IsExternal: false, ExternalUri: null);

    private static TrackPreference Pref(string? audio, SubtitleMode mode = SubtitleMode.Off, string? sub = null) =>
        new(audio, mode, sub);

    private static readonly SubtitleTrack[] NoSubs = [];

    [Fact]
    public void RememberedAudioLanguageWins()
    {
        var result = TrackSelector.Select([A(1, "hun", isDefault: true), A(2, "eng")], NoSubs, Pref("eng"), Pref("hun"));
        Assert.Equal(2, result.AudioIndex);
    }

    [Fact]
    public void FallsBackToDefaultsWhenRememberedLanguageMissing()
    {
        var result = TrackSelector.Select([A(1, "ger"), A(2, "hun")], NoSubs, Pref("eng"), Pref("hun"));
        Assert.Equal(2, result.AudioIndex);
    }

    [Fact]
    public void FallsBackToFileDefaultTrack()
    {
        var result = TrackSelector.Select([A(1, "ger"), A(2, "fre", isDefault: true)], NoSubs, Pref("eng"), Pref("eng"));
        Assert.Equal(2, result.AudioIndex);
    }

    [Fact]
    public void FallsBackToFirstTrackWhenNoDefault()
    {
        var result = TrackSelector.Select([A(4, "ger"), A(5, "fre")], NoSubs, null, Pref("eng"));
        Assert.Equal(4, result.AudioIndex);
    }

    [Fact]
    public void NoAudioTracksGivesNullAudio()
    {
        var result = TrackSelector.Select([], NoSubs, Pref("eng"), Pref("eng"));
        Assert.Null(result.AudioIndex);
    }

    [Fact]
    public void SubtitleOffGivesNull()
    {
        var result = TrackSelector.Select([], [S(3, "eng")], Pref(null, SubtitleMode.Off, "eng"), Pref(null, SubtitleMode.Full, "eng"));
        Assert.Null(result.SubtitleIndex);
    }

    [Fact]
    public void ForcedOnlyPicksForcedTrackInLanguage()
    {
        var result = TrackSelector.Select([], [S(3, "eng"), S(4, "eng", forced: true)],
            Pref(null, SubtitleMode.ForcedOnly, "eng"), Pref(null));
        Assert.Equal(4, result.SubtitleIndex);
    }

    [Fact]
    public void ForcedOnlyWithoutForcedTrackGivesNull()
    {
        var result = TrackSelector.Select([], [S(3, "eng")], Pref(null, SubtitleMode.ForcedOnly, "eng"), Pref(null));
        Assert.Null(result.SubtitleIndex);
    }

    [Fact]
    public void FullPrefersNonForced()
    {
        var result = TrackSelector.Select([], [S(3, "eng", forced: true), S(4, "eng")],
            Pref(null, SubtitleMode.Full, "eng"), Pref(null));
        Assert.Equal(4, result.SubtitleIndex);
    }

    [Fact]
    public void FullFallsBackToForcedInLanguage()
    {
        var result = TrackSelector.Select([], [S(3, "ger"), S(4, "eng", forced: true)],
            Pref(null, SubtitleMode.Full, "eng"), Pref(null));
        Assert.Equal(4, result.SubtitleIndex);
    }

    [Fact]
    public void FileDefaultSubtitleIsNeverAutoPicked()
    {
        var result = TrackSelector.Select([], [S(3, "ger", isDefault: true)],
            Pref(null, SubtitleMode.Full, "eng"), Pref(null, SubtitleMode.Full, "eng"));
        Assert.Null(result.SubtitleIndex);
    }

    [Fact]
    public void SubtitleLanguageFallsBackToDefaults()
    {
        var result = TrackSelector.Select([], [S(3, "ger"), S(4, "hun")],
            Pref(null, SubtitleMode.Full, "eng"), Pref(null, SubtitleMode.ForcedOnly, "hun"));
        Assert.Equal(4, result.SubtitleIndex); // mode from remembered (Full), language from defaults
    }

    [Fact]
    public void SubtitleModeComesFromDefaultsWhenNothingRemembered()
    {
        var result = TrackSelector.Select([], [S(3, "eng")], null, Pref(null, SubtitleMode.Full, "eng"));
        Assert.Equal(3, result.SubtitleIndex);
    }

    [Fact]
    public void PreferenceLanguageIsNormalized()
    {
        var result = TrackSelector.Select([A(1, "ger"), A(2, "eng")], [S(3, "eng")],
            Pref("en", SubtitleMode.Full, "EN-us"), Pref("de"));
        Assert.Equal(2, result.AudioIndex);
        Assert.Equal(3, result.SubtitleIndex);
    }

    [Fact]
    public void UndeterminedTracksDoNotMatchARealLanguage()
    {
        var notPicked = TrackSelector.Select([A(1, "und"), A(2, "eng")], NoSubs, Pref("eng"), Pref("eng"));
        Assert.Equal(2, notPicked.AudioIndex);

        var pickedAsDefault = TrackSelector.Select([A(1, "ger"), A(2, "und", isDefault: true)], NoSubs, Pref("eng"), Pref("eng"));
        Assert.Equal(2, pickedAsDefault.AudioIndex);
    }

    [Fact]
    public void NullPreferenceLanguageDoesNotMatchUndeterminedTracks()
    {
        // Pre-flight ruling: a missing preference language is "no preference", never a match for "und".
        var result = TrackSelector.Select([A(1, "und"), A(2, "ger", isDefault: true)], NoSubs, Pref(null), Pref(null));
        Assert.Equal(2, result.AudioIndex);
    }
}
