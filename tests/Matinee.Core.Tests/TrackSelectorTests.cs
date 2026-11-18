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

    private static SubtitleTrack Named(int index, string lang, string streamTitle, bool forced = false) =>
        new(index, lang, $"{streamTitle} - display", false, forced, false, null, streamTitle);

    private static readonly SubtitleTrack[] Fansubs =
    [
        Named(3, "eng", "Stylized Subtitles [NeoGohan]"),
        Named(4, "eng", "Signs/Songs [Ploffy]", forced: true),
        Named(5, "eng", "Basic Subtitles [iKaos]"),
        Named(6, "und", "English Dubtitles [Hikari]"),
        Named(7, "jpn", "JP Subtitles [butler]"),
    ];

    [Fact]
    public void RememberedSubtitleTitleWinsWithinLanguage()
    {
        var remembered = new TrackPreference(null, SubtitleMode.Full, "eng", "Basic Subtitles [iKaos]");

        Assert.Equal(5, TrackSelector.Select([], Fansubs, remembered, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void TitleMatchIsCaseAndSpaceInsensitive()
    {
        var remembered = new TrackPreference(null, SubtitleMode.Full, "eng", "  basic subtitles [ikaos] ");

        Assert.Equal(5, TrackSelector.Select([], Fansubs, remembered, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void RememberedTitleFindsTrackWithoutLanguageTag()
    {
        var remembered = new TrackPreference(null, SubtitleMode.Full, null, "English Dubtitles [Hikari]");

        Assert.Equal(6, TrackSelector.Select([], Fansubs, remembered, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void TitleMatchIgnoresBracketedCreditsThatChangePerEpisode()
    {
        // Real titles from the user's library: the credits in brackets differ between episodes.
        SubtitleTrack[] later =
        [
            Named(3, "eng", "Stylized subtitles"),
            Named(4, "eng", "Basic subtitles"),
            Named(5, "eng", "English Dubtitles [Hikari/Ghosty64]"),
        ];
        var dub = new TrackPreference(null, SubtitleMode.Full, "eng", "English Dubtitles [Hikari/Mario2109]");
        var basic = new TrackPreference(null, SubtitleMode.Full, "eng", "Basic Subtitles [iKaos]");

        Assert.Equal(5, TrackSelector.Select([], later, dub, Pref(null)).SubtitleIndex);
        Assert.Equal(4, TrackSelector.Select([], later, basic, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void ExactTitleBeatsALooseMatch()
    {
        SubtitleTrack[] both = [Named(3, "eng", "Basic subtitles"), Named(4, "eng", "Basic Subtitles [iKaos]")];
        var remembered = new TrackPreference(null, SubtitleMode.Full, "eng", "Basic Subtitles [iKaos]");

        Assert.Equal(4, TrackSelector.Select([], both, remembered, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void TitleThatIsOnlyCreditsDoesNotMatchEverything()
    {
        SubtitleTrack[] tracks = [Named(3, "eng", "[GroupA]"), Named(4, "eng", "[GroupB]")];
        var remembered = new TrackPreference(null, SubtitleMode.Full, "eng", "[GroupB]");

        Assert.Equal(4, TrackSelector.Select([], tracks, remembered, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void UnknownTitleFallsBackToLanguageRules()
    {
        var remembered = new TrackPreference(null, SubtitleMode.Full, "eng", "Some Other Group");

        Assert.Equal(3, TrackSelector.Select([], Fansubs, remembered, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void TitleNeverOverridesTheMode()
    {
        var forcedOnly = new TrackPreference(null, SubtitleMode.ForcedOnly, "eng", "Basic Subtitles [iKaos]");
        var off = new TrackPreference(null, SubtitleMode.Off, "eng", "Basic Subtitles [iKaos]");

        Assert.Equal(4, TrackSelector.Select([], Fansubs, forcedOnly, Pref(null)).SubtitleIndex);
        Assert.Null(TrackSelector.Select([], Fansubs, off, Pref(null)).SubtitleIndex);
    }

    [Fact]
    public void NullPreferenceLanguageDoesNotMatchUndeterminedTracks()
    {
        // Pre-flight ruling: a missing preference language is "no preference", never a match for "und".
        var result = TrackSelector.Select([A(1, "und"), A(2, "ger", isDefault: true)], NoSubs, Pref(null), Pref(null));
        Assert.Equal(2, result.AudioIndex);
    }
}
