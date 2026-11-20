using Avalonia.Headless.XUnit;
using Matinee.App.Playback;
using Matinee.Core.Trickplay;
using SkiaSharp;

namespace Matinee.App.Tests;

public sealed class PreviewJpegTests
{
    /// <summary>320×180 in mpv's bgr0 (alpha 0), rows padded to 1344 bytes, a smooth gradient.</summary>
    private static VideoFrame Gradient()
    {
        const int width = 320, height = 180, stride = 1344;
        var bytes = new byte[stride * height];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var i = y * stride + x * 4;
            bytes[i] = (byte)(x * 255 / width); // blue
            bytes[i + 1] = (byte)(y * 255 / height); // green
            bytes[i + 2] = 128; // red
            bytes[i + 3] = 0;
        }
        return new VideoFrame(TimeSpan.Zero, width, height, stride, bytes);
    }

    [Fact]
    public void EncodedFrameDecodesOpaqueAndSmall()
    {
        var jpeg = PreviewJpeg.Encode(Gradient());

        using var decoded = SKBitmap.Decode(jpeg);
        Assert.Equal((320, 180), (decoded.Width, decoded.Height));
        var centre = decoded.GetPixel(160, 90);
        Assert.Equal(255, centre.Alpha);
        Assert.InRange(centre.Blue, 128 - 12, 128 + 12);
        Assert.InRange(centre.Green, 127 - 12, 127 + 12);
        Assert.InRange(centre.Red, 128 - 12, 128 + 12);
        Assert.True(jpeg.Length < 40_000, $"{jpeg.Length} bytes");
    }

    [Fact]
    public void LooksCompleteRejectsTruncated()
    {
        var jpeg = PreviewJpeg.Encode(Gradient());

        Assert.True(PreviewJpeg.LooksComplete(jpeg));
        Assert.False(PreviewJpeg.LooksComplete(jpeg[..(jpeg.Length / 2)]));
        Assert.False(PreviewJpeg.LooksComplete([]));
        Assert.False(PreviewJpeg.LooksComplete([0xFF, 0xD8]));
    }

    [AvaloniaFact]
    public void ToImageReturnsNullForGarbage() => Assert.Null(PreviewJpeg.ToImage([1, 2, 3]));

    [AvaloniaFact]
    public void ToImageDecodesAPreview() => Assert.NotNull(PreviewJpeg.ToImage(PreviewJpeg.Encode(Gradient())));
}
