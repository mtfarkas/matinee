using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;
using Matinee.Mpv;

namespace Matinee.App.Features.Player;

/// <summary>
/// The Linux video view: mpv renders into this OpenGL control through its render API (spike:
/// docs/superpowers/spikes/2026-11-21-linux-video.md). The render context is created and freed inside the GL callbacks,
/// where Avalonia has the context current. It must be freed before mpv is destroyed: <see cref="DetachAsync"/> waits
/// for the next GL callback, and gives up (false) when none comes in time, e.g. while the window is minimized.
/// </summary>
public sealed class MpvGlView : OpenGlControlBase
{
    /// <summary>How long attaching waits for OpenGL; none by then (no GL, software rendering) means no video.</summary>
    internal static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(5);

    internal static readonly TimeSpan DetachTimeout = TimeSpan.FromSeconds(3);

    private OpenGlSurface? _pendingAttach;
    private TaskCompletionSource? _attached;
    private TaskCompletionSource<bool>? _detached;
    private MpvRenderContext? _render;
    private bool _holdsContext;

    internal TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>mpv's frame in pixels: the control's size times the screen's scaling (HiDPI, fractional scaling).</summary>
    internal static PixelSize RenderSize(Size bounds, double scaling) =>
        new((int)Math.Round(bounds.Width * scaling), (int)Math.Round(bounds.Height * scaling));

    /// <summary>For tests: behave as if a render context existed (the headless platform has no OpenGL).</summary>
    internal void MarkAttachedForTest() => _holdsContext = true;

    /// <summary>Creates mpv's render context on this view's GL context, at the next GL callback. Throws
    /// <see cref="VideoOutputException"/> when that fails or no GL callback comes within <see cref="AttachTimeout"/>.</summary>
    public async Task AttachAsync(OpenGlSurface surface)
    {
        var attached = _attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingAttach = surface;
        RequestNextFrameRendering();
        if (await Task.WhenAny(attached.Task, Task.Delay(AttachTimeout, Time)) != attached.Task)
        {
            _pendingAttach = null;
            throw new VideoOutputException("OpenGL didn't start (no OpenGL, or Avalonia fell back to software rendering).");
        }
        await attached.Task;
    }

    /// <summary>Frees the render context at the next GL callback. False when it couldn't be freed within
    /// <see cref="DetachTimeout"/> (then mpv must be left alive).</summary>
    public async Task<bool> DetachAsync()
    {
        _pendingAttach = null;
        if (!_holdsContext) return true;
        var detached = _detached ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(RequestNextFrameRendering);
        return await Task.WhenAny(detached.Task, Task.Delay(DetachTimeout, Time)) == detached.Task && await detached.Task;
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_detached is { } detached)
        {
            Free();
            detached.TrySetResult(true);
            return;
        }
        if (_pendingAttach is { } surface)
        {
            _pendingAttach = null;
            Attach(gl, surface);
        }
        var size = RenderSize(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        _render?.Render(fb, size.Width, size.Height);
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        Free();
        _detached?.TrySetResult(true);
    }

    private void Attach(GlInterface gl, OpenGlSurface surface)
    {
        try
        {
            var mpv = surface.Mpv ?? throw new VideoOutputException("mpv isn't set up for OpenGL.");
            _render = MpvRenderContext.CreateOpenGl(mpv, gl.GetProcAddress, Platform.Linux.X11.Display);
            _holdsContext = true;
            _render.Updated += () => Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Render);
            _attached?.TrySetResult();
        }
        catch (VideoOutputException e)
        {
            _attached?.TrySetException(e);
        }
    }

    private void Free()
    {
        _render?.Dispose();
        _render = null;
        _holdsContext = false;
    }
}
