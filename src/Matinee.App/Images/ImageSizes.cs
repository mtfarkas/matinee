namespace Matinee.App.Images;

/// <summary>Image widths requested from the server. A handful of fixed sizes keeps the Pi's resize cache and ours small,
/// and the same poster drawn at slightly different sizes reuses one file.</summary>
public static class ImageSizes
{
    private static readonly int[] Buckets = [160, 240, 320, 480, 640, 960, 1280, 1920];

    /// <summary>The smallest bucket at least as wide as the slot in physical pixels.</summary>
    public static int Bucket(double logicalWidth, double renderScaling)
    {
        var pixels = logicalWidth * renderScaling;
        if (double.IsNaN(pixels) || pixels <= 0) return Buckets[0];
        foreach (var bucket in Buckets)
            if (bucket >= Math.Ceiling(pixels)) return bucket;
        return Buckets[^1];
    }
}
