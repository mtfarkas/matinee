using System.Globalization;
using Matinee.App.Formatting;
using Matinee.Core;

namespace Matinee.App.Tests;

public class LabelsTests
{
    private static MediaItem Ep(int? season, int? episode, double? runtimeMin, double? resumeMin) =>
        new("e", "The Trial", MediaItemKind.Episode, "s", "Show", season, episode,
            runtimeMin is { } r ? TimeSpan.FromMinutes(r) : null, resumeMin is { } p ? TimeSpan.FromMinutes(p) : null, false);

    private static MediaItem Named(string? series, int? season, int? episode, MediaItemKind kind = MediaItemKind.Episode) =>
        new("e", "The Trial", kind, "s", series, season, episode, null, null, false);

    [Theory]
    [InlineData("Show", 2, 5, "S2 E5")]
    [InlineData("Show", null, 5, null)]
    [InlineData("Show", 2, null, null)]
    public void EpisodeCodeNeedsBothNumbers(string? series, int? season, int? episode, string? expected) =>
        Assert.Equal(expected, Labels.EpisodeCode(Named(series, season, episode)));

    [Theory]
    [InlineData("Show", 2, 5, "Show · S2 E5")]
    [InlineData("Show", null, 5, "Show")]
    [InlineData(null, 2, 5, "S2 E5")]
    [InlineData(null, null, null, "")]
    public void SeriesAndCodeDropsMissingParts(string? series, int? season, int? episode, string expected) =>
        Assert.Equal(expected, Labels.SeriesAndCode(Named(series, season, episode)));

    [Theory]
    [InlineData(2, 5, "S2 E5 · The Trial")]
    [InlineData(null, 5, "The Trial")]
    public void CodeAndNameFallsBackToTheName(int? season, int? episode, string expected) =>
        Assert.Equal(expected, Labels.CodeAndName(Named("Show", season, episode)));

    [Theory]
    [InlineData(5, "E5 · The Trial")]
    [InlineData(null, "The Trial")]
    public void NumberAndNameFallsBackToTheName(int? episode, string expected) =>
        Assert.Equal(expected, Labels.NumberAndName(Named("Show", 1, episode)));

    [Fact]
    public void MovieHasNoEpisodeCode() => Assert.Null(Labels.EpisodeCode(Named(null, null, null, MediaItemKind.Movie)));

    [Fact]
    public void NextUpShowsSeasonEpisodeAndTimeLeft() => Assert.Equal("S2 E5 · The Trial · 22 min left", Labels.NextUp(Ep(2, 5, 44, 22)));

    [Fact]
    public void NextUpRoundsMinutesLeftUp() => Assert.Equal("S2 E5 · The Trial · 1 min left", Labels.NextUp(Ep(2, 5, 44, 43.5)));

    [Fact]
    public void NextUpWithoutResumeShowsRuntime() => Assert.Equal("S1 E1 · The Trial · 44 min", Labels.NextUp(Ep(1, 1, 44, null)));

    [Fact]
    public void NextUpLabelHandlesMissingNumbersAndRuntime()
    {
        Assert.Equal("The Trial · 44 min", Labels.NextUp(Ep(null, 5, 44, null)));
        Assert.Equal("S2 E5 · The Trial", Labels.NextUp(Ep(2, 5, null, 10)));
        Assert.Equal("The Trial", Labels.NextUp(Ep(null, null, null, null)));
        // A movie's card already shows its name as the title.
        var movie = new MediaItem("m", "Film", MediaItemKind.Movie, null, null, null, null, TimeSpan.FromMinutes(90), TimeSpan.FromMinutes(30), false);
        Assert.Equal("60 min left", Labels.NextUp(movie));
    }

    [Fact]
    public void LabelsFormatPositionsRuntimesAndBitrates()
    {
        Assert.Equal("1 h 42 min", Labels.Runtime(TimeSpan.FromMinutes(102)));
        Assert.Equal("2 h", Labels.Runtime(TimeSpan.FromMinutes(120)));
        Assert.Equal("22 min", Labels.Runtime(TimeSpan.FromMinutes(22)));
        Assert.Equal("1 min", Labels.Runtime(TimeSpan.FromSeconds(20)));
        Assert.Equal("", Labels.Runtime(null));

        Assert.Equal("18:40", Labels.Position(TimeSpan.Parse("00:18:40", CultureInfo.InvariantCulture)));
        Assert.Equal("0:05", Labels.Position(TimeSpan.FromSeconds(5)));
        Assert.Equal("1:02:03", Labels.Position(TimeSpan.Parse("01:02:03", CultureInfo.InvariantCulture)));

        Assert.Equal("12.4 Mbps", Labels.Bitrate(12_400_000));
        Assert.Equal("850 kbps", Labels.Bitrate(850_000));
        Assert.Equal("", Labels.Bitrate(null));
    }

    [Fact]
    public void VersionLabelNamesResolutionRangeCodecAndSize()
    {
        Assert.Equal("Remux · 4K · Dolby Vision · HEVC · 58.2 GB",
            Labels.Version(new MediaVersion("Remux", 3840, 2160, "hevc", "DOVIWithHDR10", 58_200_000_000, "mkv")));
        // Scope (1920x800) is still 1080p; SDR isn't worth saying.
        Assert.Equal("1080p · H.264 · 9.8 GB", Labels.Version(new MediaVersion(null, 1920, 800, "h264", "SDR", 9_800_000_000, "mp4")));
        Assert.Equal("720p · HDR10+ · AV1 · 850 MB", Labels.Version(new MediaVersion(" ", 1280, 720, "av1", "HDR10Plus", 850_000_000, null)));
        Assert.Equal("576p · HDR · MPEG-2", Labels.Version(new MediaVersion(null, 720, 576, "mpeg2video", "HDR", null, null)));
        Assert.Equal("HLG · VC1", Labels.Version(new MediaVersion(null, null, null, "vc1", "HLG", null, null)));
        Assert.Equal("", Labels.Version(new MediaVersion(null, null, null, null, null, null, null)));
    }

    [Fact]
    public void ProgressIsResumeOverRuntimeOrNull()
    {
        Assert.Equal(0.5, Labels.Progress(Ep(1, 1, 44, 22)));
        Assert.Null(Labels.Progress(Ep(1, 1, 44, null)));
        Assert.Null(Labels.Progress(Ep(1, 1, null, 10)));
        Assert.Equal(1.0, Labels.Progress(Ep(1, 1, 44, 60)));
    }

    [Fact]
    public void BufferingLabel()
    {
        Assert.Equal("Buffering · 12 s buffered · 3.4 MB/s", Labels.Buffering(true, TimeSpan.FromSeconds(12.4), 3_400_000));
        Assert.Equal("Buffering · 850 kB/s", Labels.Buffering(true, null, 850_000));
        Assert.Equal("Buffering", Labels.Buffering(true, null, null));
        Assert.Null(Labels.Buffering(false, TimeSpan.FromSeconds(12), 3_400_000));
    }

    [Fact]
    public void EpisodeCountWords()
    {
        Assert.Equal("0 episodes", Labels.EpisodeCount(0));
        Assert.Equal("1 episode", Labels.EpisodeCount(1));
        Assert.Equal("12 episodes", Labels.EpisodeCount(12));
    }

    [Theory]
    [InlineData(7.354, "★ 7.4")]
    [InlineData(8.0, "★ 8.0")]
    [InlineData(10.0, "★ 10")]
    [InlineData(0.0, "")]
    public void CommunityRatingIsAStarAndOneDecimal(double rating, string expected) =>
        Assert.Equal(expected, Labels.CommunityRating(rating));

    [Fact]
    public void CriticRatingIsAPercentage()
    {
        Assert.Equal("Critics 96%", Labels.CriticRating(96));
        Assert.Equal("", Labels.CriticRating(null));
    }

    [Fact]
    public void EndsAtIsNowPlusTimeLeftInLocalShortTime()
    {
        var now = new DateTimeOffset(2026, 11, 23, 20, 12, 30, TimeSpan.FromHours(1));
        var expected = new DateTimeOffset(2026, 11, 23, 21, 43, 30, TimeSpan.FromHours(1)).ToString("t", CultureInfo.CurrentCulture);

        Assert.Equal($"Ends at {expected}", Labels.EndsAt(now, TimeSpan.FromMinutes(91)));
        Assert.Equal("", Labels.EndsAt(now, null));
        Assert.Equal("", Labels.EndsAt(now, TimeSpan.Zero));
    }

    [Fact]
    public void TimeLeftForEndsAtSubtractsTheResumePoint()
    {
        Assert.Equal(TimeSpan.FromMinutes(22), Labels.Remaining(Ep(1, 1, 44, 22)));
        Assert.Equal(TimeSpan.FromMinutes(44), Labels.Remaining(Ep(1, 1, 44, null)));
        Assert.Null(Labels.Remaining(Ep(1, 1, null, null)));
    }
}
