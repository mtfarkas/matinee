using System.Runtime.InteropServices;
using System.Text;

namespace Matinee.Mpv;

/// <summary>
/// mpv's OpenGL render context: mpv draws each video frame into the host's framebuffer (the Linux video view's
/// Avalonia OpenGL control). Create, render and dispose with the host's GL context current, on the host's GL thread.
/// It must be disposed before the mpv handle is destroyed (<see cref="OpenGlSurface.Release"/>).
/// </summary>
public sealed unsafe class MpvRenderContext : IDisposable
{
    private nint _ctx;
    private GCHandle _self;
    private readonly Func<string, nint> _getProcAddress;

    private MpvRenderContext(Func<string, nint> getProcAddress) => _getProcAddress = getProcAddress;

    /// <summary>A new frame is ready to render. Raised on mpv's thread.</summary>
    public event Action? Updated;

    /// <summary>Creates the context on <paramref name="mpv"/> (initialized, <c>vo=libmpv</c>). <paramref name="x11Display"/>
    /// is the X11 <c>Display*</c> (0 when unknown), which mpv needs for VA-API hardware decoding.</summary>
    public static MpvRenderContext CreateOpenGl(MpvHandle mpv, Func<string, nint> getProcAddress, nint x11Display)
    {
        var context = new MpvRenderContext(getProcAddress);
        context._self = GCHandle.Alloc(context);
        var api = Encoding.ASCII.GetBytes("opengl\0");
        var init = new MpvRender.OpenGlInitParams
        {
            GetProcAddress = &GetProcAddress,
            GetProcAddressCtx = GCHandle.ToIntPtr(context._self),
        };
        nint ctx;
        int rc;
        fixed (byte* a = api)
        {
            var p = stackalloc MpvRender.Param[4];
            var i = 0;
            p[i++] = new MpvRender.Param { Type = MpvRender.ParamApiType, Data = a };
            p[i++] = new MpvRender.Param { Type = MpvRender.ParamOpenGlInitParams, Data = &init };
            if (x11Display != 0) p[i++] = new MpvRender.Param { Type = MpvRender.ParamX11Display, Data = (void*)x11Display };
            p[i] = default;
            rc = MpvRender.mpv_render_context_create(&ctx, mpv.Pointer, p);
        }
        if (rc < 0)
        {
            context._self.Free();
            throw new VideoOutputException($"mpv couldn't render with OpenGL ({Marshal.PtrToStringUTF8(MpvNative.mpv_error_string(rc))}).");
        }
        context._ctx = ctx;
        MpvRender.mpv_render_context_set_update_callback(ctx, (nint)(delegate* unmanaged<nint, void>)&OnUpdate,
            GCHandle.ToIntPtr(context._self));
        return context;
    }

    /// <summary>Renders the current frame into framebuffer <paramref name="fbo"/> of <paramref name="width"/> ×
    /// <paramref name="height"/> pixels. Never waits for the frame's display time (the caller is the UI thread).</summary>
    public void Render(int fbo, int width, int height)
    {
        if (_ctx == 0 || width <= 0 || height <= 0) return;
        var target = new MpvRender.OpenGlFbo { Fbo = fbo, W = width, H = height };
        int flip = 1, block = 0;
        var p = stackalloc MpvRender.Param[4];
        p[0] = new MpvRender.Param { Type = MpvRender.ParamOpenGlFbo, Data = &target };
        p[1] = new MpvRender.Param { Type = MpvRender.ParamFlipY, Data = &flip };
        p[2] = new MpvRender.Param { Type = MpvRender.ParamBlockForTargetTime, Data = &block };
        p[3] = default;
        MpvRender.mpv_render_context_render(_ctx, p);
    }

    public void Dispose()
    {
        if (_ctx == 0) return;
        MpvRender.mpv_render_context_set_update_callback(_ctx, 0, 0);
        MpvRender.mpv_render_context_free(_ctx);
        _ctx = 0;
        _self.Free();
    }

    [UnmanagedCallersOnly]
    private static nint GetProcAddress(nint ctx, byte* name) =>
        ((MpvRenderContext)GCHandle.FromIntPtr(ctx).Target!)._getProcAddress(Marshal.PtrToStringUTF8((nint)name)!);

    [UnmanagedCallersOnly]
    private static void OnUpdate(nint ctx)
    {
        if (GCHandle.FromIntPtr(ctx).Target is MpvRenderContext context) context.Updated?.Invoke();
    }
}
