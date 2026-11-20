using Matinee.Core.Playback;

namespace Matinee.Core.Trickplay;

/// <summary>One preview frame: 32-bit BGRX rows, top row first, <see cref="Stride"/> bytes apart.</summary>
public sealed record VideoFrame(TimeSpan Position, int Width, int Height, int Stride, byte[] Bgra);

/// <summary>Where the background pass grabs frames, in the order it grabs them.</summary>
public static class CoarseSchedule
{
    /// <summary>
    /// About <paramref name="target"/> slots over the file, never closer than <paramref name="minSpacing"/> (10 s by
    /// default), at least one; each position is its slot's centre. They're visited by halving (the middle, then the
    /// quarters, the eighths …), so after a few frames there's a rough frame everywhere along the bar.
    /// </summary>
    public static IReadOnlyList<TimeSpan> Positions(TimeSpan duration, int target = 120, TimeSpan? minSpacing = null)
    {
        if (duration <= TimeSpan.Zero) return [];
        var spacing = minSpacing ?? TimeSpan.FromSeconds(10);
        var count = Math.Max(1, Math.Min(target, (int)(duration / spacing)));
        var slot = duration / count;

        var order = new List<TimeSpan>(count);
        var ranges = new Queue<(int Lo, int Hi)>();
        ranges.Enqueue((0, count));
        while (ranges.Count > 0)
        {
            var (lo, hi) = ranges.Dequeue();
            if (lo >= hi) continue;
            var mid = (lo + hi) / 2;
            order.Add(slot * (mid + 0.5));
            ranges.Enqueue((lo, mid));
            ranges.Enqueue((mid + 1, hi));
        }
        return order;
    }
}

/// <summary>When the background pass may read: the video always wins.</summary>
public static class TrickplayGate
{
    /// <summary>Never while buffering. Paused playback reads nothing, so it's fine. Otherwise only with comfortably more
    /// than <paramref name="threshold"/> cached ahead, or a full cache (a high-bitrate file may never hold more).</summary>
    public static bool IsHealthy(PlayerState state, bool cacheFull, TimeSpan threshold)
    {
        if (state.IsBuffering) return false;
        if (state.IsPaused) return true;
        return cacheFull || state.BufferedAhead >= threshold;
    }
}

/// <summary>The current video's preview frames, within a byte budget. Hover frames go before coarse ones, oldest
/// first. Thread-safe.</summary>
public sealed class FrameStore(long budgetBytes)
{
    private static readonly TimeSpan Same = TimeSpan.FromMilliseconds(500);
    private readonly Lock _gate = new();
    private readonly List<(VideoFrame Frame, bool Coarse, long Order)> _frames = [];
    private long _order;

    public long Bytes
    {
        get { lock (_gate) return _frames.Sum(f => (long)f.Frame.Bgra.Length); }
    }

    public void Add(VideoFrame frame, bool coarse)
    {
        lock (_gate)
        {
            _frames.RemoveAll(f => (f.Frame.Position - frame.Position).Duration() < Same);
            _frames.Add((frame, coarse, _order++));
            var bytes = _frames.Sum(f => (long)f.Frame.Bgra.Length);
            while (bytes > budgetBytes && _frames.Count > 1)
            {
                var hover = _frames.FindIndex(f => !f.Coarse); // in insertion order, so the first is the oldest
                var victim = hover >= 0 ? hover : 0;
                bytes -= _frames[victim].Frame.Bgra.Length;
                _frames.RemoveAt(victim);
            }
        }
    }

    /// <summary>The closest frame, or null; with <paramref name="within"/>, only a frame at most that far away.</summary>
    public VideoFrame? Nearest(TimeSpan position, TimeSpan? within = null)
    {
        lock (_gate)
        {
            if (_frames.Count == 0) return null;
            var nearest = _frames.MinBy(f => (f.Frame.Position - position).Duration()).Frame;
            return within is { } limit && (nearest.Position - position).Duration() > limit ? null : nearest;
        }
    }

    /// <summary>A frame for (about) this position is already here.</summary>
    public bool Has(TimeSpan position)
    {
        lock (_gate) return _frames.Any(f => (f.Frame.Position - position).Duration() < Same);
    }
}

/// <summary>How many coarse frames the pass may make within its read budget, from the cost of the first few.</summary>
public sealed class ReadBudget(long budgetBytes, int minFrames, int targetFrames)
{
    private const int Samples = 3;
    private long _total;
    private int _count;

    /// <summary>The target until 3 frames have been measured; then the budget over their average cost, between the
    /// floor and the target.</summary>
    public int Allowed => _count < Samples
        ? targetFrames
        : (int)Math.Clamp(budgetBytes / Math.Max(1, _total / _count), Math.Min(minFrames, targetFrames), targetFrames);

    public void Record(long bytes)
    {
        _total += bytes;
        _count++;
    }
}
