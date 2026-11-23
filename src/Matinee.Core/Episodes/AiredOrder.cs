namespace Matinee.Core.Episodes;

/// <summary>Watch order with specials placed where they aired, as Jellyfin does (its AiredEpisodeOrderComparer and
/// season filter): a special with a <see cref="SpecialPlacement"/> also belongs to that numbered season, sitting just
/// before its AirsBeforeEpisode, at the start of the season with no episode given, or after the whole season when it
/// airs after it (AirsAfter wins over AirsBefore). Specials placed at the same spot keep their own number order. The
/// Specials season itself ignores placements and lists by number.</summary>
public static class AiredOrder
{
    public const int SpecialsSeason = 0;

    /// <summary>The numbered season a special is placed in, or null (not a special, or not placed).</summary>
    public static int? PlacedSeason(MediaItem episode) =>
        episode.SeasonNumber == SpecialsSeason ? episode.Placement?.AirsAfterSeason ?? episode.Placement?.AirsBeforeSeason : null;

    /// <summary>True for a special placed inside a numbered season.</summary>
    public static bool IsPlaced(MediaItem episode) => PlacedSeason(episode) is not null and not SpecialsSeason;

    /// <summary>True when <paramref name="episode"/> is a special placed in numbered season <paramref name="season"/>.</summary>
    public static bool IsPlacedIn(MediaItem episode, int? season) =>
        season is { } n and not SpecialsSeason && PlacedSeason(episode) == n;

    /// <summary>One season's episodes in watch order: its own episodes, plus (for a numbered season) the specials
    /// placed in it. Episodes without a number come last, before any special airing after the season.</summary>
    public static List<MediaItem> Season(IEnumerable<MediaItem> episodes, int? season) =>
        Sort(episodes.Where(e => e.SeasonNumber == season || IsPlacedIn(e, season)), usePlacement: season != SpecialsSeason);

    /// <summary>Sorted by season (no season last), then by number within it (no number last). With
    /// <paramref name="usePlacement"/>, placed specials sort inside their aired season.</summary>
    public static List<MediaItem> Sort(IEnumerable<MediaItem> episodes, bool usePlacement = true) =>
        episodes.OrderBy(e => Key(e, usePlacement)).ToList();

    // (no season, season, slot within it, tier at that slot, special's own number). Tiers at one slot: specials airing
    // before an episode (0), regular episodes (1), specials airing after the season (2, at the last slot).
    private static (bool, int, int, int, int) Key(MediaItem e, bool usePlacement)
    {
        var number = e.EpisodeNumber ?? int.MaxValue;
        if (usePlacement && IsPlaced(e) && e.Placement is { } p)
        {
            if (p.AirsAfterSeason is { } after) return (false, after, int.MaxValue, 2, number);
            return (false, p.AirsBeforeSeason!.Value, p.AirsBeforeEpisode ?? int.MinValue, 0, number);
        }
        return (e.SeasonNumber is null, e.SeasonNumber ?? 0, number, 1, 0);
    }
}
