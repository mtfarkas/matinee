using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;

namespace LinuxVideoSpike;

/// <summary>mpv's render API drawing into Avalonia's OpenGL control. The render context is created on GL init, and
/// <see cref="Ready"/> fires after it, because mpv must have its render context before <c>loadfile</c>.</summary>
internal sealed unsafe class VideoControl : OpenGlControlBase
{
    private readonly Mpv _mpv;
    private readonly bool _passX11Display;
    private nint _render;
    private GCHandle _self;
    private GlInterface? _gl;

    public VideoControl(Mpv mpv, bool passX11Display)
    {
        _mpv = mpv;
        _passX11Display = passX11Display;
    }

    public event Action<string>? Ready;
    public string GlInfo { get; private set; } = "";
    public int Frames { get; private set; }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _gl = gl;
        GlInfo = $"{Str(gl, 0x1F00)} | {Str(gl, 0x1F01)} | {Str(gl, 0x1F02)}";
        _self = GCHandle.Alloc(this);

        var apiType = Mpv.Utf8("opengl");
        var init = new MpvNative.OpenGlInitParams { GetProcAddress = &GetProcAddress, GetProcAddressCtx = GCHandle.ToIntPtr(_self) };
        var display = _passX11Display ? MpvNative.XOpenDisplay(0) : 0;
        fixed (byte* api = apiType)
        {
            var p = stackalloc MpvNative.RenderParam[4];
            var i = 0;
            p[i++] = new() { Type = MpvNative.ParamApiType, Data = api };
            p[i++] = new() { Type = MpvNative.ParamOpenGlInitParams, Data = &init };
            if (display != 0) p[i++] = new() { Type = MpvNative.ParamX11Display, Data = (void*)display };
            p[i] = default;
            nint ctx;
            Mpv.Check(MpvNative.mpv_render_context_create(&ctx, _mpv.Handle, p), "render_context_create");
            _render = ctx;
        }
        MpvNative.mpv_render_context_set_update_callback(_render, &OnUpdate, GCHandle.ToIntPtr(_self));
        Console.WriteLine($"[spike] GL: {GlInfo}; X11 display passed to mpv: {display != 0}");
        Ready?.Invoke(GlInfo);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_render == 0) return;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var fbo = new MpvNative.OpenGlFbo { Fbo = fb, W = (int)(Bounds.Width * scale), H = (int)(Bounds.Height * scale) };
        var flip = 1;
        var p = stackalloc MpvNative.RenderParam[3];
        p[0] = new() { Type = MpvNative.ParamOpenGlFbo, Data = &fbo };
        p[1] = new() { Type = MpvNative.ParamFlipY, Data = &flip };
        p[2] = default;
        MpvNative.mpv_render_context_render(_render, p);
        Frames++;
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (_render != 0) MpvNative.mpv_render_context_free(_render);
        _render = 0;
        if (_self.IsAllocated) _self.Free();
    }

    [UnmanagedCallersOnly]
    private static nint GetProcAddress(nint ctx, byte* name)
    {
        var self = (VideoControl)GCHandle.FromIntPtr(ctx).Target!;
        return self._gl!.GetProcAddress(Marshal.PtrToStringUTF8((nint)name)!);
    }

    // Called on mpv's thread when a new frame is ready.
    [UnmanagedCallersOnly]
    private static void OnUpdate(nint ctx)
    {
        var self = (VideoControl)GCHandle.FromIntPtr(ctx).Target!;
        Dispatcher.UIThread.Post(self.RequestNextFrameRendering, DispatcherPriority.Render);
    }

    private static string Str(GlInterface gl, int name)
    {
        try { return gl.GetString(name) ?? "?"; } catch { return "?"; }
    }
}
