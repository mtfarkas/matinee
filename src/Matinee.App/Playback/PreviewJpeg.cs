using Avalonia.Media;
using Avalonia.Media.Imaging;
using Matinee.Core.Trickplay;
using SkiaSharp;

namespace Matinee.App.Playback;

/// <summary>Preview thumbnails as small JPEGs: about 12–18 KB for a 320 px frame, where the raw pixels are 230 KB.
/// They're what's kept in memory and on disk; only the one on screen is decoded.</summary>
public static class PreviewJpeg
{
    /// <summary>Encodes a frame as an opaque JPEG. The fourth byte of each pixel is ignored (mpv's <c>bgr0</c> leaves
    /// it 0).</summary>
    public static byte[] Encode(VideoFrame frame, int quality = 75)
    {
        var info = new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(frame.Bgra, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            using var pixmap = new SKPixmap(info, pin.AddrOfPinnedObject(), frame.Stride);
            using var image = SKImage.FromPixels(pixmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            return data.ToArray();
        }
        finally
        {
            pin.Free();
        }
    }

    /// <summary>The bytes start and end like a whole JPEG (a crash mid-write leaves one that doesn't).</summary>
    public static bool LooksComplete(byte[] bytes) =>
        bytes is [0xFF, 0xD8, .., 0xFF, 0xD9] && bytes.Length >= 4;

    /// <summary>The thumbnail as an Avalonia image, or null for bytes that aren't a whole JPEG or don't decode.</summary>
    public static IImage? ToImage(byte[] jpeg)
    {
        if (!LooksComplete(jpeg)) return null;
        try
        {
            using var stream = new MemoryStream(jpeg);
            return new Bitmap(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
