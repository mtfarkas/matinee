using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace LinuxVideoSpike;

/// <summary>Minimal libmpv binding: client API plus the OpenGL render API.</summary>
internal static unsafe partial class MpvNative
{
    private const string Lib = "libmpv.so.2";

    [LibraryImport(Lib)] public static partial nint mpv_create();
    [LibraryImport(Lib)] public static partial int mpv_initialize(nint ctx);
    [LibraryImport(Lib)] public static partial void mpv_terminate_destroy(nint ctx);
    [LibraryImport(Lib)] public static partial int mpv_set_option_string(nint ctx, byte* name, byte* data);
    [LibraryImport(Lib)] public static partial int mpv_command(nint ctx, byte** args);
    [LibraryImport(Lib)] public static partial byte* mpv_get_property_string(nint ctx, byte* name);
    [LibraryImport(Lib)] public static partial void mpv_free(void* data);
    [LibraryImport(Lib)] public static partial nint mpv_error_string(int error);

    public const int ParamApiType = 1, ParamOpenGlInitParams = 2, ParamOpenGlFbo = 3, ParamFlipY = 4, ParamX11Display = 8;

    [StructLayout(LayoutKind.Sequential)]
    public struct RenderParam
    {
        public int Type;
        public void* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OpenGlInitParams
    {
        public delegate* unmanaged<nint, byte*, nint> GetProcAddress;
        public nint GetProcAddressCtx;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OpenGlFbo
    {
        public int Fbo, W, H, InternalFormat;
    }

    [LibraryImport(Lib)] public static partial int mpv_render_context_create(nint* res, nint mpv, RenderParam* param);
    [LibraryImport(Lib)] public static partial int mpv_render_context_render(nint ctx, RenderParam* param);
    [LibraryImport(Lib)] public static partial void mpv_render_context_set_update_callback(nint ctx, delegate* unmanaged<nint, void> callback, nint data);
    [LibraryImport(Lib)] public static partial void mpv_render_context_free(nint ctx);

    [LibraryImport("libX11.so.6")] public static partial nint XOpenDisplay(nint name);
}

internal sealed unsafe class Mpv : IDisposable
{
    public nint Handle { get; private set; }

    public Mpv() => Handle = MpvNative.mpv_create();

    public void SetOption(string name, string value)
    {
        fixed (byte* n = Utf8(name))
        fixed (byte* v = Utf8(value))
            Check(MpvNative.mpv_set_option_string(Handle, n, v), $"set {name}");
    }

    public void Initialize() => Check(MpvNative.mpv_initialize(Handle), "initialize");

    public void Command(params string[] args)
    {
        var buffers = args.Select(a => GCHandle.Alloc(Utf8(a), GCHandleType.Pinned)).ToArray();
        try
        {
            var ptrs = stackalloc byte*[args.Length + 1];
            for (var i = 0; i < args.Length; i++) ptrs[i] = (byte*)buffers[i].AddrOfPinnedObject();
            ptrs[args.Length] = null;
            Check(MpvNative.mpv_command(Handle, ptrs), $"command {args[0]}");
        }
        finally
        {
            foreach (var b in buffers) b.Free();
        }
    }

    public string? GetString(string name)
    {
        fixed (byte* n = Utf8(name))
        {
            var p = MpvNative.mpv_get_property_string(Handle, n);
            if (p == null) return null;
            try { return Marshal.PtrToStringUTF8((nint)p); }
            finally { MpvNative.mpv_free(p); }
        }
    }

    public double? GetDouble(string name) =>
        double.TryParse(GetString(name), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    public void Dispose()
    {
        if (Handle == 0) return;
        MpvNative.mpv_terminate_destroy(Handle);
        Handle = 0;
    }

    public static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + '\0');

    public static void Check(int rc, string what)
    {
        if (rc < 0)
            throw new InvalidOperationException($"mpv {what} failed: {Marshal.PtrToStringUTF8(MpvNative.mpv_error_string(rc))}");
    }
}
