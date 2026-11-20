using Matinee.Core.Playback;

namespace Matinee.Core.Trickplay;

/// <summary>
/// A video split into fixed stretches of <see cref="Interval"/> (the last one shorter), each with exactly one
/// thumbnail: hovering anywhere in a stretch always shows that stretch's thumbnail, so the picture only changes when
/// the stretch does.
/// </summary>
public sealed record PreviewSlots(TimeSpan Duration, TimeSpan Interval)
{
    /// <summary>How many slots cover the video; 0 without a duration or an interval.</summary>
    public int Count { get; } = Duration <= TimeSpan.Zero || Interval <= TimeSpan.Zero
        ? 0
        : (int)Math.Ceiling(Duration / Interval);

    /// <summary>The slot holding <paramref name="position"/>, clamped to the video; -1 when there are no slots.</summary>
    public int IndexOf(TimeSpan position) =>
        Count == 0 ? -1 : (int)Math.Clamp(Math.Floor(position / Interval), 0, Count - 1);

    /// <summary>The middle of slot <paramref name="index"/>: where its thumbnail is taken.</summary>
    public TimeSpan Middle(int index)
    {
        var start = Interval * index;
        var end = Interval * (index + 1) < Duration ? Interval * (index + 1) : Duration;
        return start + (end - start) / 2;
    }

    /// <summary>Every slot once, by halving (the middle, then the quarters, the eighths …), so after a few thumbnails
    /// there's one everywhere along the bar.</summary>
    public IReadOnlyList<int> FillOrder()
    {
        var order = new List<int>(Count);
        var ranges = new Queue<(int Lo, int Hi)>();
        ranges.Enqueue((0, Count));
        while (ranges.Count > 0)
        {
            var (lo, hi) = ranges.Dequeue();
            if (lo >= hi) continue;
            var mid = (lo + hi) / 2;
            order.Add(mid);
            ranges.Enqueue((lo, mid));
            ranges.Enqueue((mid + 1, hi));
        }
        return order;
    }
}

/// <summary>When thumbnails may be made: the video always wins.</summary>
public static class PreviewGate
{
    private static readonly TimeSpan Ahead = TimeSpan.FromSeconds(10), EndSlack = TimeSpan.FromSeconds(1);

    /// <summary>The background fill: never while stalled. Paused playback reads nothing, so it's fine. Otherwise with
    /// 10 s or more buffered ahead, a full cache (a high-bitrate file may never hold more), or the buffer reaching the
    /// end of the file (the last stretch can never have 10 s ahead). An unknown buffer isn't enough.</summary>
    public static bool CanFill(PlayerState state, bool cacheFull, TimeSpan duration)
    {
        if (state.IsBuffering) return false;
        if (state.IsPaused || cacheFull) return true;
        return state.BufferedAhead >= Ahead || state.BufferedUntil >= duration - EndSlack;
    }

    /// <summary>The thumbnail under the pointer (and its neighbours): anything but a stall.</summary>
    public static bool CanHover(PlayerState state) => !state.IsBuffering;
}
