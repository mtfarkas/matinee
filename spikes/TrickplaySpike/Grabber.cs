using System.Runtime.InteropServices;
using System.Text;

namespace TrickplaySpike;

/// <summary>A hidden libmpv that decodes keyframes and draws them into memory with the software render API.</summary>
public sealed unsafe class Grabber : IDisposable
{
    private const string Lib = "libmpv-2.dll";

    [DllImport(Lib)] private static extern nint mpv_create();
    [DllImport(Lib)] private static extern int mpv_initialize(nint ctx);
    [DllImport(Lib)] private static extern void mpv_terminate_destroy(nint ctx);
    [DllImport(Lib)] private static extern int mpv_set_option_string(nint ctx, byte* name, byte* value);
    [DllImport(Lib)] private static extern int mpv_command(nint ctx, byte** args);
    [DllImport(Lib)] private static extern int mpv_get_property(nint ctx, byte* name, int format, void* data);
    [DllImport(Lib)] private static extern void mpv_free(void* data);
    [DllImport(Lib)] private static extern MpvEventRaw* mpv_wait_event(nint ctx, double timeout);
    [DllImport(Lib)] private static extern byte* mpv_error_string(int error);
    [DllImport(Lib)] private static extern int mpv_render_context_create(nint* res, nint mpv, RenderParam* param);
    [DllImport(Lib)] private static extern int mpv_render_context_render(nint ctx, RenderParam* param);
    [DllImport(Lib)] private static extern ulong mpv_render_context_update(nint ctx);
    [DllImport(Lib)] private static extern void mpv_render_context_set_update_callback(nint ctx, nint callback, nint data);
    [DllImport(Lib)] private static extern void mpv_render_context_free(nint ctx);

    [StructLayout(LayoutKind.Sequential)]
    private struct RenderParam { public int Type; public void* Data; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MpvEventRaw { public int EventId; public int Error; public ulong ReplyUserdata; public void* Data; }

    private const int ParamApiType = 1, ParamSwSize = 17, ParamSwFormat = 18, ParamSwStride = 19, ParamSwPointer = 20;
    private const int EventShutdown = 1, EventEndFile = 7, EventFileLoaded = 8, EventPlaybackRestart = 21;
    private const int FormatString = 1, FormatInt64 = 4, FormatDouble = 5;

    private readonly nint _mpv;
    private readonly nint _render;
    private readonly SemaphoreSlim _updated = new(0);
    private readonly GCHandle _self;
    private static readonly delegate* unmanaged<nint, void> UpdateCallback = &OnUpdate;

    public Grabber(string hwdec, IEnumerable<(string Key, string Value)> extra)
    {
        _mpv = mpv_create();
        if (_mpv == 0) throw new InvalidOperationException("mpv_create failed");
        foreach (var (k, v) in new[]
        {
            ("config", "no"), ("terminal", "yes"), ("msg-level", "all=warn"), ("input-default-bindings", "no"),
            ("load-scripts", "no"), ("ytdl", "no"), ("osc", "no"),
            ("vo", "libmpv"), ("hwdec", hwdec), ("aid", "no"), ("sid", "no"), ("sub-auto", "no"), ("audio-file-auto", "no"),
            ("pause", "yes"), ("idle", "yes"), ("keep-open", "yes"), ("hr-seek", "no"), ("demuxer-thread", "no"),
            // Read as little as possible beyond the frame we want.
            ("cache", "no"), ("demuxer-readahead-secs", "0"), ("demuxer-max-back-bytes", "0"),
        })
            Check(Set(k, v), $"option {k}");
        foreach (var (k, v) in extra) Check(Set(k, v), $"option {k}");
        Check(mpv_initialize(_mpv), "initialize");

        var api = Utf8("sw");
        fixed (byte* a = api)
        {
            var p = stackalloc RenderParam[2];
            p[0] = new RenderParam { Type = ParamApiType, Data = a };
            p[1] = default;
            nint rc;
            Check(mpv_render_context_create(&rc, _mpv, p), "render_context_create");
            _render = rc;
        }
        _self = GCHandle.Alloc(this);
        mpv_render_context_set_update_callback(_render, (nint)UpdateCallback, GCHandle.ToIntPtr(_self));
    }

    [UnmanagedCallersOnly]
    private static void OnUpdate(nint data) => ((Grabber)GCHandle.FromIntPtr(data).Target!)._updated.Release();

    public void AddHeader(string header) => Command("change-list", "http-header-fields", "append", header);

    public void Open(string url)
    {
        Command("loadfile", url, "replace");
        WaitFor(EventFileLoaded, TimeSpan.FromSeconds(30));
    }

    public double? Duration => GetDouble("duration");
    public (long W, long H)? DisplaySize =>
        GetInt64("dwidth") is { } w && GetInt64("dheight") is { } h ? (w, h) : null;
    public string? Get(string name) => GetString(name);

    /// <summary>Seeks to the keyframe at or before <paramref name="seconds"/> and waits for its frame to be decoded.</summary>
    public void SeekToFrame(double seconds, TimeSpan timeout)
    {
        mpv_render_context_update(_render); // drop any pending frame notice from before
        while (_updated.Wait(0)) { }
        Command("seek", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "absolute+keyframes");
        var deadline = DateTime.UtcNow + timeout;
        bool restarted = false, frame = false;
        while (!(restarted && frame))
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"no frame at {seconds:0.0}s");
            var ev = mpv_wait_event(_mpv, 0.005);
            if (ev->EventId == EventPlaybackRestart) restarted = true;
            if (ev->EventId is EventShutdown) throw new InvalidOperationException("mpv shut down");
            if (_updated.Wait(0) && (mpv_render_context_update(_render) & 1) != 0) frame = true;
        }
    }

    /// <summary>Draws the current frame as 32-bit BGRX (bottom row last).</summary>
    public byte[] Render(int width, int height, out int stride)
    {
        stride = (width * 4 + 63) / 64 * 64;
        var size = (nuint)(stride * height);
        var buffer = NativeMemory.AlignedAlloc(size, 64);
        try
        {
            var dims = stackalloc int[2] { width, height };
            nuint s = (nuint)stride;
            var fmt = Utf8("bgr0");
            fixed (byte* f = fmt)
            {
                var p = stackalloc RenderParam[5];
                p[0] = new RenderParam { Type = ParamSwSize, Data = dims };
                p[1] = new RenderParam { Type = ParamSwFormat, Data = f };
                p[2] = new RenderParam { Type = ParamSwStride, Data = &s };
                p[3] = new RenderParam { Type = ParamSwPointer, Data = buffer };
                p[4] = default;
                Check(mpv_render_context_render(_render, p), "render");
            }
            var bytes = new byte[(int)size];
            Marshal.Copy((nint)buffer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
        }
    }

    private void WaitFor(int eventId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var ev = mpv_wait_event(_mpv, 0.05);
            if (ev->EventId == eventId) return;
            if (ev->EventId == EventEndFile) throw new InvalidOperationException("mpv could not open the file");
        }
        throw new TimeoutException($"mpv event {eventId} didn't arrive");
    }

    private int Set(string name, string value)
    {
        fixed (byte* n = Utf8(name)) fixed (byte* v = Utf8(value)) return mpv_set_option_string(_mpv, n, v);
    }

    private void Command(params string[] args)
    {
        var bufs = args.Select(a => GCHandle.Alloc(Utf8(a), GCHandleType.Pinned)).ToArray();
        try
        {
            var ptrs = stackalloc byte*[args.Length + 1];
            for (var i = 0; i < args.Length; i++) ptrs[i] = (byte*)bufs[i].AddrOfPinnedObject();
            ptrs[args.Length] = null;
            Check(mpv_command(_mpv, ptrs), $"command {args[0]}");
        }
        finally { foreach (var b in bufs) b.Free(); }
    }

    private double? GetDouble(string name)
    {
        double v;
        fixed (byte* n = Utf8(name)) return mpv_get_property(_mpv, n, FormatDouble, &v) < 0 ? null : v;
    }

    private long? GetInt64(string name)
    {
        long v;
        fixed (byte* n = Utf8(name)) return mpv_get_property(_mpv, n, FormatInt64, &v) < 0 ? null : v;
    }

    private string? GetString(string name)
    {
        byte* v = null;
        fixed (byte* n = Utf8(name)) if (mpv_get_property(_mpv, n, FormatString, &v) < 0) return null;
        try { return Marshal.PtrToStringUTF8((nint)v); } finally { mpv_free(v); }
    }

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    private static void Check(int error, string what)
    {
        if (error < 0) throw new InvalidOperationException($"{what}: {Marshal.PtrToStringUTF8((nint)mpv_error_string(error))}");
    }

    public void Dispose()
    {
        mpv_render_context_free(_render);
        mpv_terminate_destroy(_mpv);
        _self.Free();
    }
}
