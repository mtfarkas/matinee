using Avalonia.Media.Imaging;
using Matinee.Core;

namespace Matinee.App.Images;

/// <summary>Resolves an <see cref="ImageRef"/> at a width bucket to a decoded bitmap: memory cache, then disk cache
/// (downloading if needed), then decode-to-width off the UI thread.</summary>
public sealed class ImageLoader(Func<IMediaServer?> server, DiskImageCache disk, LruCache<string, Bitmap> memory)
{
    public static string KeyFor(ImageRef image, int bucket) => $"{image.ItemId}_{image.Kind}_{image.Tag}_{bucket}";

    public bool TryGetCached(ImageRef image, int bucket, out Bitmap bitmap) => memory.TryGet(KeyFor(image, bucket), out bitmap);

    public async Task<Bitmap?> LoadAsync(ImageRef image, int bucket, CancellationToken ct)
    {
        var key = KeyFor(image, bucket);
        if (memory.TryGet(key, out var cached)) return cached;
        if (server() is not { } mediaServer) return null;

        var path = await disk.GetFileAsync(mediaServer.GetImageUri(image, bucket), key, ct).ConfigureAwait(false);
        if (path is null) return null;

        var bitmap = await Task.Run(() => Decode(path, bucket), ct).ConfigureAwait(false);
        if (bitmap is not null) memory.Add(key, bitmap);
        return bitmap;
    }

    private static Bitmap? Decode(string path, int width)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.MediumQuality);
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            // A truncated or non-image file: drop it so the next attempt downloads again.
            try { File.Delete(path); } catch (IOException) { }
            return null;
        }
    }
}
