using System.Runtime.InteropServices;
using Matinee.App.Playback;
using Matinee.Core.Trickplay;

namespace Matinee.App.Tests;

public sealed class FrameImagesTests
{
    [Fact]
    public void CopyIsOpaqueWhenTheFrameHasZeroAlpha()
    {
        // 2×1 frame in mpv's bgr0: the fourth byte is 0; the source stride is padded to 12, the target's to 10.
        var frame = new VideoFrame(TimeSpan.Zero, 2, 1, 12, [10, 20, 30, 0, 40, 50, 60, 0, 9, 9, 9, 9]);
        var target = new byte[10];

        var pin = GCHandle.Alloc(target, GCHandleType.Pinned);
        try
        {
            FrameImages.CopyOpaque(frame, pin.AddrOfPinnedObject(), 10);
        }
        finally
        {
            pin.Free();
        }

        Assert.Equal([10, 20, 30, 255, 40, 50, 60, 255, 0, 0], target);
    }

    [Fact]
    public void CopyHandlesSeveralRows()
    {
        var frame = new VideoFrame(TimeSpan.Zero, 1, 2, 4, [1, 2, 3, 0, 4, 5, 6, 0]);
        var target = new byte[16];

        var pin = GCHandle.Alloc(target, GCHandleType.Pinned);
        try
        {
            FrameImages.CopyOpaque(frame, pin.AddrOfPinnedObject(), 8);
        }
        finally
        {
            pin.Free();
        }

        Assert.Equal([1, 2, 3, 255, 0, 0, 0, 0, 4, 5, 6, 255, 0, 0, 0, 0], target);
    }
}
