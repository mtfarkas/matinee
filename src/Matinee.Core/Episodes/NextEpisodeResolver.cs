namespace Matinee.Core.Episodes;

/// <summary>Finds the episode to autoplay after the current one.</summary>
public static class NextEpisodeResolver
{
    private const int SpecialsSeason = 0;

    public static MediaItem? Next(IReadOnlyList<MediaItem> seriesEpisodes, string currentEpisodeId)
    {
        var current = seriesEpisodes.FirstOrDefault(e => e.Id == currentEpisodeId);
        if (current is null) return null;

        var includeSpecials = current.SeasonNumber == SpecialsSeason;
        var ordered = seriesEpisodes
            .Where(e => includeSpecials || e.SeasonNumber != SpecialsSeason)
            .OrderBy(e => e.SeasonNumber is null)
            .ThenBy(e => e.SeasonNumber)
            .ThenBy(e => e.EpisodeNumber is null)
            .ThenBy(e => e.EpisodeNumber)
            .ToList();

        var index = ordered.FindIndex(e => e.Id == currentEpisodeId);
        return index >= 0 && index + 1 < ordered.Count ? ordered[index + 1] : null;
    }
}
