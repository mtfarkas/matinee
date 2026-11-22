using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Matinee.App.Features.Player;
using Matinee.Mpv;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class MpvGlViewTests
{
    [Fact]
    public void RenderSizeIsInPixels()
    {
        Assert.Equal(new PixelSize(2560, 1440), MpvGlView.RenderSize(new Size(1280, 720), 2.0));
        Assert.Equal(new PixelSize(800, 450), MpvGlView.RenderSize(new Size(640, 360), 1.25));
        Assert.Equal(new PixelSize(0, 500), MpvGlView.RenderSize(new Size(0, 500), 1.0));
    }

    [AvaloniaFact]
    public async Task NoGlAttachTimesOut()
    {
        // The headless platform has no OpenGL, like a machine where Avalonia fell back to software rendering.
        var time = new FakeTimeProvider();
        var view = new MpvGlView { Time = time };

        var attach = view.AttachAsync(new OpenGlSurface());
        time.Advance(MpvGlView.AttachTimeout);

        await Assert.ThrowsAsync<VideoOutputException>(() => attach);
    }

    [AvaloniaFact]
    public async Task DetachWithoutGlGivesUp()
    {
        // A render context and no GL callbacks (a minimized window): mpv must not be destroyed under it.
        var time = new FakeTimeProvider();
        var view = new MpvGlView { Time = time };
        view.MarkAttachedForTest();

        var detach = view.DetachAsync();
        Assert.False(detach.IsCompleted);
        time.Advance(MpvGlView.DetachTimeout);

        Assert.False(await detach);
    }

    [AvaloniaFact]
    public async Task DetachWhenNothingAttachedIsImmediate() => Assert.True(await new MpvGlView().DetachAsync());

    [AvaloniaFact]
    public void LinuxPlayerViewHasOverlayInWindow()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the Linux player view");
        var view = new PlayerView();
        var window = new Avalonia.Controls.Window { Content = view };
        window.Show();

        Assert.Contains(view.GetVisualDescendants(), v => v is MpvGlView);
        Assert.Contains(view.GetVisualDescendants(), v => v is PlayerOverlayView);
        Assert.DoesNotContain(window.OwnedWindows, w => w is PlayerOverlayWindow);
        window.Close();
    }
}
