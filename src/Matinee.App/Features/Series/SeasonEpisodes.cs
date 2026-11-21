using Matinee.Core;

namespace Matinee.App.Features.Series;

public static class SeasonEpisodes
{
    /// <summary>By episode number, episodes without a number last.</summary>
    public static List<MediaItem> Order(IEnumerable<MediaItem> episodes) =>
        episodes.OrderBy(e => e.EpisodeNumber is null).ThenBy(e => e.EpisodeNumber).ToList();
}
