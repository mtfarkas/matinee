using System.Net;

namespace TrickplaySpike;

/// <summary>A localhost HTTP proxy in front of one stream URL. It adds the auth headers (so mpv never sees the token)
/// and counts every byte read from the server.</summary>
public sealed class CountingProxy : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly HttpClient _http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.None });
    private readonly Uri _target;
    private readonly IReadOnlyDictionary<string, string> _headers;
    private long _bytes;
    private int _requests;

    public CountingProxy(Uri target, IReadOnlyDictionary<string, string> headers)
    {
        _target = target;
        _headers = headers;
        var port = FreePort();
        Url = $"http://localhost:{port}/stream";
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _listener.Start();
        _ = Task.Run(AcceptLoop);
    }

    public string Url { get; }
    public long Bytes => Interlocked.Read(ref _bytes);
    public int Requests => Volatile.Read(ref _requests);

    private async Task AcceptLoop()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            _ = Task.Run(() => Handle(ctx));
        }
    }

    private async Task Handle(HttpListenerContext ctx)
    {
        Interlocked.Increment(ref _requests);
        if (_target.IsFile)
        {
            await ServeFile(ctx);
            return;
        }
        try
        {
            using var req = new HttpRequestMessage(new HttpMethod(ctx.Request.HttpMethod), _target);
            foreach (var (k, v) in _headers) req.Headers.TryAddWithoutValidation(k, v);
            if (ctx.Request.Headers["Range"] is { } range) req.Headers.TryAddWithoutValidation("Range", range);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            ctx.Response.StatusCode = (int)resp.StatusCode;
            if (resp.Content.Headers.ContentLength is { } len) ctx.Response.ContentLength64 = len;
            if (resp.Content.Headers.ContentType is { } type) ctx.Response.ContentType = type.ToString();
            if (resp.Content.Headers.ContentRange is { } cr) ctx.Response.Headers["Content-Range"] = cr.ToString();
            ctx.Response.Headers["Accept-Ranges"] = "bytes";
            await using var body = await resp.Content.ReadAsStreamAsync();
            var buf = new byte[64 * 1024];
            int n;
            while ((n = await body.ReadAsync(buf)) > 0)
            {
                Interlocked.Add(ref _bytes, n);
                await ctx.Response.OutputStream.WriteAsync(buf.AsMemory(0, n));
            }
            ctx.Response.Close();
        }
        catch
        {
            // mpv closes connections when it seeks; that's expected.
            try { ctx.Response.Abort(); } catch { }
        }
    }

    /// <summary>Serves a local file with Range support, as a stand-in server, so reads can be counted offline.</summary>
    private async Task ServeFile(HttpListenerContext ctx)
    {
        try
        {
            await using var file = File.OpenRead(_target.LocalPath);
            var length = file.Length;
            long start = 0, end = length - 1;
            if (ctx.Request.Headers["Range"] is { } range && range.StartsWith("bytes="))
            {
                var parts = range[6..].Split('-');
                start = long.Parse(parts[0]);
                if (parts.Length > 1 && parts[1].Length > 0) end = long.Parse(parts[1]);
                ctx.Response.StatusCode = 206;
                ctx.Response.Headers["Content-Range"] = $"bytes {start}-{end}/{length}";
            }
            ctx.Response.ContentLength64 = end - start + 1;
            ctx.Response.ContentType = "video/x-matroska";
            ctx.Response.Headers["Accept-Ranges"] = "bytes";
            file.Position = start;
            var buf = new byte[64 * 1024];
            var left = end - start + 1;
            while (left > 0)
            {
                var n = await file.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)));
                if (n == 0) break;
                Interlocked.Add(ref _bytes, n);
                await ctx.Response.OutputStream.WriteAsync(buf.AsMemory(0, n));
                left -= n;
            }
            ctx.Response.Close();
        }
        catch
        {
            try { ctx.Response.Abort(); } catch { }
        }
    }

    private static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    public void Dispose()
    {
        _listener.Stop();
        _http.Dispose();
    }
}
