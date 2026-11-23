namespace Matinee.Core.Episodes;

/// <summary>Finds the episode to autoplay after the current one, in <see cref="AiredOrder"/>: specials placed in a
/// season play inside it, other specials are skipped. While watching an unplaced special, every special plays in
/// number order first and the numbered seasons follow.</summary>
public static class NextEpisodeResolver
{
    public static MediaItem? Next(IReadOnlyList<MediaItem> seriesEpisodes, string currentEpisodeId)
    {
        var current = seriesEpisodes.FirstOrDefault(e => e.Id == currentEpisodeId);
        if (current is null) return null;

        var inSpecials = current.SeasonNumber == AiredOrder.SpecialsSeason && !AiredOrder.IsPlaced(current);
        var ordered = inSpecials
            ? AiredOrder.Sort(seriesEpisodes, usePlacement: false)
            : AiredOrder.Sort(seriesEpisodes.Where(e => e.SeasonNumber != AiredOrder.SpecialsSeason || AiredOrder.IsPlaced(e)));

        var index = ordered.FindIndex(e => e.Id == currentEpisodeId);
        return index >= 0 && index + 1 < ordered.Count ? ordered[index + 1] : null;
    }
}
