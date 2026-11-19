namespace Matinee.Core.Tests;

public class MediaItemExtensionsTests
{
    private static MediaItem Item(MediaItemKind kind, string? seriesId) =>
        new("i", "Name", kind, seriesId, null, null, null, null, null, false);

    [Theory]
    [InlineData(MediaItemKind.Episode, "series-1", "series-1")]
    [InlineData(MediaItemKind.Episode, "", null)]
    [InlineData(MediaItemKind.Episode, null, null)]
    [InlineData(MediaItemKind.Movie, "series-1", null)]
    [InlineData(MediaItemKind.Season, "series-1", null)]
    public void SeriesKeyIsTheSeriesOfAnEpisode(MediaItemKind kind, string? seriesId, string? expected) =>
        Assert.Equal(expected, Item(kind, seriesId).SeriesKey());
}
