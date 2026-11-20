using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Matinee.Core.Trickplay;

namespace Matinee.App.Playback;

/// <summary>Preview frames as Avalonia images. UI thread.</summary>
public static class FrameImages
{
    public static IImage? ToBitmap(VideoFrame frame)
    {
        var bitmap = new WriteableBitmap(new PixelSize(frame.Width, frame.Height), new Vector(96, 96), PixelFormat.Bgra8888,
            AlphaFormat.Opaque);
        using var target = bitmap.Lock();
        var rowBytes = frame.Width * 4;
        for (var y = 0; y < frame.Height; y++)
            Marshal.Copy(frame.Bgra, y * frame.Stride, target.Address + y * target.RowBytes, rowBytes);
        return bitmap;
    }
}
