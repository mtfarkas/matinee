using System.Runtime.InteropServices;
using System.Text;

namespace VideoOverlaySpike;

/// <summary>Minimal libmpv binding for the spike: just enough to play, seek and read the position.</summary>
internal static unsafe partial class MpvNative
{
    private const string Lib = "libmpv-2.dll";

    [LibraryImport(Lib)] public static partial nint mpv_create();
    [LibraryImport(Lib)] public static partial int mpv_initialize(nint ctx);
    [LibraryImport(Lib)] public static partial void mpv_terminate_destroy(nint ctx);
    [LibraryImport(Lib)] public static partial int mpv_set_option_string(nint ctx, byte* name, byte* data);
    [LibraryImport(Lib)] public static partial int mpv_command(nint ctx, byte** args);
    [LibraryImport(Lib)] public static partial byte* mpv_get_property_string(nint ctx, byte* name);
    [LibraryImport(Lib)] public static partial void mpv_free(void* data);
    [LibraryImport(Lib)] public static partial nint mpv_error_string(int error);
}

internal sealed unsafe class Mpv : IDisposable
{
    private nint _ctx;

    public Mpv() => _ctx = MpvNative.mpv_create();

    public void SetOption(string name, string value)
    {
        fixed (byte* n = Utf8(name))
        fixed (byte* v = Utf8(value))
            Check(MpvNative.mpv_set_option_string(_ctx, n, v), $"set {name}");
    }

    public void Initialize() => Check(MpvNative.mpv_initialize(_ctx), "initialize");

    public void Command(params string[] args)
    {
        var buffers = args.Select(a => GCHandle.Alloc(Utf8(a), GCHandleType.Pinned)).ToArray();
        try
        {
            var ptrs = stackalloc byte*[args.Length + 1];
            for (var i = 0; i < args.Length; i++) ptrs[i] = (byte*)buffers[i].AddrOfPinnedObject();
            ptrs[args.Length] = null;
            Check(MpvNative.mpv_command(_ctx, ptrs), $"command {args[0]}");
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
            var p = MpvNative.mpv_get_property_string(_ctx, n);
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
        if (_ctx == 0) return;
        MpvNative.mpv_terminate_destroy(_ctx);
        _ctx = 0;
    }

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + '\0');

    private static void Check(int rc, string what)
    {
        if (rc < 0)
            throw new InvalidOperationException($"mpv {what} failed: {Marshal.PtrToStringUTF8(MpvNative.mpv_error_string(rc))}");
    }
}
