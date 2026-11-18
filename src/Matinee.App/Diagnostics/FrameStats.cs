namespace Matinee.App.Diagnostics;

/// <summary>Frame intervals while scrolling: count, median, 95th percentile, worst, and how many exceeded 50 ms (a
/// visible hitch).</summary>
public sealed record FrameSummary(int Frames, double P50Ms, double P95Ms, double MaxMs, int Over50Ms);

public static class FrameStats
{
    public static FrameSummary Summarize(IReadOnlyList<TimeSpan> intervals)
    {
        if (intervals.Count == 0) return new FrameSummary(0, 0, 0, 0, 0);
        var ms = intervals.Select(i => i.TotalMilliseconds).Order().ToArray();
        // Nearest rank: the smallest value with at least p of the samples at or below it.
        double Percentile(double p) => ms[Math.Clamp((int)Math.Ceiling(p * ms.Length) - 1, 0, ms.Length - 1)];
        return new FrameSummary(ms.Length, Percentile(0.5), Percentile(0.95), ms[^1], ms.Count(v => v > 50));
    }
}
