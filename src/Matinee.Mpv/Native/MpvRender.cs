using System.Runtime.InteropServices;

namespace Matinee.Mpv;

/// <summary>The libmpv render API (mpv/render.h): the software target (frame grabber) and OpenGL (the Linux video view).</summary>
internal static unsafe partial class MpvRender
{
    private const string Lib = "libmpv-2.dll";

    public const int ParamApiType = 1, ParamSwSize = 17, ParamSwFormat = 18, ParamSwStride = 19, ParamSwPointer = 20;
    public const int ParamOpenGlInitParams = 2, ParamOpenGlFbo = 3, ParamFlipY = 4, ParamX11Display = 8,
        ParamBlockForTargetTime = 12;

    /// <summary>MPV_RENDER_UPDATE_FRAME: a new frame is ready to draw.</summary>
    public const ulong UpdateFrame = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Param
    {
        public int Type;
        public void* Data;
    }

    /// <summary>mpv_opengl_init_params.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct OpenGlInitParams
    {
        public delegate* unmanaged<nint, byte*, nint> GetProcAddress;
        public nint GetProcAddressCtx;
    }

    /// <summary>mpv_opengl_fbo.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct OpenGlFbo
    {
        public int Fbo, W, H, InternalFormat;
    }

    [LibraryImport(Lib)] public static partial int mpv_render_context_create(nint* res, nint mpv, Param* param);
    [LibraryImport(Lib)] public static partial int mpv_render_context_render(nint ctx, Param* param);
    [LibraryImport(Lib)] public static partial ulong mpv_render_context_update(nint ctx);
    [LibraryImport(Lib)] public static partial void mpv_render_context_set_update_callback(nint ctx, nint callback, nint data);
    [LibraryImport(Lib)] public static partial void mpv_render_context_free(nint ctx);
}
