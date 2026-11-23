using Matinee.Core.Episodes;

namespace Matinee.Core.Playback;

/// <summary>Items to play one after another ("Play all" or "Shuffle" on a show, a season or a collection). The
/// session asks it for the item after the current one instead of the show's aired order.</summary>
public sealed class PlayQueue
{
    private PlayQueue(IReadOnlyList<MediaItem> items) => Items = items;

    public IReadOnlyList<MediaItem> Items { get; }

    public MediaItem? First => Items.Count > 0 ? Items[0] : null;

    public bool Contains(string itemId) => Index(itemId) >= 0;

    /// <summary>The item after <paramref name="itemId"/>; null at the end or when it isn't queued.</summary>
    public MediaItem? After(string itemId)
    {
        var index = Index(itemId);
        return index >= 0 && index + 1 < Items.Count ? Items[index + 1] : null;
    }

    private int Index(string itemId)
    {
        for (var i = 0; i < Items.Count; i++)
            if (Items[i].Id == itemId) return i;
        return -1;
    }

    /// <summary>The items as given, or shuffled.</summary>
    public static PlayQueue Of(IEnumerable<MediaItem> items, bool shuffle, Random? random = null)
    {
        var list = items.DistinctBy(i => i.Id).ToList();
        if (shuffle) (random ?? Random.Shared).Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list));
        return new PlayQueue(list);
    }

    /// <summary>A whole show in aired order, as autoplay goes: specials placed in a season play there, the rest are
    /// left out.</summary>
    public static PlayQueue Series(IEnumerable<MediaItem> episodes, bool shuffle, Random? random = null) =>
        Of(AiredOrder.Sort(episodes.Where(e => e.SeasonNumber != AiredOrder.SpecialsSeason || AiredOrder.IsPlaced(e))), shuffle, random);

    /// <summary>One season as its page lists it (with the specials placed in it).</summary>
    public static PlayQueue Season(IEnumerable<MediaItem> episodes, int? season, bool shuffle, Random? random = null) =>
        Of(AiredOrder.Season(episodes, season), shuffle, random);
}
