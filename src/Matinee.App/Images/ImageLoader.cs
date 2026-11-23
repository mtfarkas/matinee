using Avalonia.Media.Imaging;
using Matinee.Core;

namespace Matinee.App.Images;

/// <summary>Resolves an <see cref="ImageRef"/> at a width bucket to a decoded bitmap: memory cache, then disk cache
/// (downloading if needed), then decode-to-width off the UI thread. Every bitmap handed out is counted as displayed
/// until <see cref="Release"/>, so evicted bitmaps are disposed as soon as nothing shows them.</summary>
public sealed class ImageLoader(Func<IMediaServer?> server, DiskImageCache disk, DisplayTrackedCache<string, Bitmap> memory)
{
    public static string KeyFor(ImageRef image, int bucket) => $"{image.ItemId}_{image.Kind}_{image.Tag}_{bucket}";

    public bool TryAcquireCached(ImageRef image, int bucket, out Bitmap bitmap) => memory.TryAcquire(KeyFor(image, bucket), out bitmap);

    /// <returns>A bitmap the caller now displays (and must <see cref="Release"/>), or null.</returns>
    public async Task<Bitmap?> AcquireAsync(ImageRef image, int bucket, CancellationToken ct)
    {
        var key = KeyFor(image, bucket);
        if (memory.TryAcquire(key, out var cached)) return cached;
        if (server() is not { } mediaServer) return null;

        var uri = mediaServer.GetImageUri(image, bucket);
        var path = await disk.GetFileAsync(uri, key, ct).ConfigureAwait(false);
        if (path is null) return null;

        Bitmap? bitmap;
        try
        {
            bitmap = await Task.Run(() => Decode(path, bucket, missingThrows: true), ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // Evicted between the hit and the decode (another download needed the room): fetch it once more.
            path = await disk.GetFileAsync(uri, key, ct).ConfigureAwait(false);
            if (path is null) return null;
            bitmap = await Task.Run(() => Decode(path, bucket, missingThrows: false), ct).ConfigureAwait(false);
        }
        if (bitmap is null) return null;
        // Another caller may have decoded the same key meanwhile; keep the cached one and drop ours.
        if (memory.TryAcquire(key, out var raced))
        {
            bitmap.Dispose();
            return raced;
        }
        memory.AddAndAcquire(key, bitmap);
        return bitmap;
    }

    public void Release(Bitmap bitmap) => memory.Release(bitmap);

    /// <summary>The image's encoded bytes at a width bucket, through the disk cache (for Windows' media controls, which
    /// decode it themselves). Null when there's no server or the download failed.</summary>
    public async Task<byte[]?> GetBytesAsync(ImageRef image, int bucket, CancellationToken ct)
    {
        if (server() is not { } mediaServer) return null;
        var key = KeyFor(image, bucket);
        var uri = mediaServer.GetImageUri(image, bucket);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var path = await disk.GetFileAsync(uri, key, ct).ConfigureAwait(false);
            if (path is null) return null;
            try
            {
                return await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                // Evicted between the hit and the read: fetch it once more.
            }
        }
        return null;
    }

    /// <param name="missingThrows">When true, a file that's gone throws (the caller downloads it again); otherwise it
    /// decodes as null.</param>
    private static Bitmap? Decode(string path, int width, bool missingThrows)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.MediumQuality);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException && !missingThrows)
        {
            return null;
        }
        catch (Exception e) when (e is not (FileNotFoundException or DirectoryNotFoundException)
                                  && e is IOException or UnauthorizedAccessException or ArgumentException
                                      or InvalidOperationException or NullReferenceException)
        {
            // A truncated or non-image file: drop it so the next attempt downloads again.
            try { File.Delete(path); } catch (Exception d) when (d is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }
}
