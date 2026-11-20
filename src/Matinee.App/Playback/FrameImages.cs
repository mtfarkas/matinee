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
        CopyOpaque(frame, target.Address, target.RowBytes);
        return bitmap;
    }

    /// <summary>Copies <paramref name="frame"/>'s rows to <paramref name="destination"/> with every alpha byte set to
    /// 255. mpv's <c>bgr0</c> leaves it 0, and <see cref="AlphaFormat.Opaque"/> isn't honoured everywhere, so the
    /// preview drew see-through.</summary>
    internal static void CopyOpaque(VideoFrame frame, nint destination, int destinationRowBytes)
    {
        var rowBytes = frame.Width * 4;
        var row = new byte[rowBytes];
        for (var y = 0; y < frame.Height; y++)
        {
            Buffer.BlockCopy(frame.Bgra, y * frame.Stride, row, 0, rowBytes);
            for (var a = 3; a < rowBytes; a += 4) row[a] = 255;
            Marshal.Copy(row, 0, destination + y * destinationRowBytes, rowBytes);
        }
    }
}
