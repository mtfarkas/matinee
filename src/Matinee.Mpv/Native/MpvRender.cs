using System.Runtime.InteropServices;

namespace Matinee.Mpv;

/// <summary>The libmpv render API (mpv/render.h), software target only, as far as the frame grabber uses it.</summary>
internal static unsafe partial class MpvRender
{
    private const string Lib = "libmpv-2.dll";

    public const int ParamApiType = 1, ParamSwSize = 17, ParamSwFormat = 18, ParamSwStride = 19, ParamSwPointer = 20;

    /// <summary>MPV_RENDER_UPDATE_FRAME: a new frame is ready to draw.</summary>
    public const ulong UpdateFrame = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Param
    {
        public int Type;
        public void* Data;
    }

    [LibraryImport(Lib)] public static partial int mpv_render_context_create(nint* res, nint mpv, Param* param);
    [LibraryImport(Lib)] public static partial int mpv_render_context_render(nint ctx, Param* param);
    [LibraryImport(Lib)] public static partial ulong mpv_render_context_update(nint ctx);
    [LibraryImport(Lib)] public static partial void mpv_render_context_set_update_callback(nint ctx, nint callback, nint data);
    [LibraryImport(Lib)] public static partial void mpv_render_context_free(nint ctx);
}
