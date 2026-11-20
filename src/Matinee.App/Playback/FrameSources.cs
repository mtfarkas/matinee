using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Matinee.Core;
using Matinee.Core.Trickplay;
using Matinee.Mpv;

namespace Matinee.App.Playback;

/// <summary>Frames Matinee makes itself, with a hidden mpv reading the same stream. The mpv is created and opened on
/// the first request, which runs on the previews' background loop, never on the UI thread.</summary>
public sealed class GrabberFrameSource(Func<MpvFrameGrabber> create, Uri stream, IReadOnlyDictionary<string, string> headers, int width)
    : IFrameSource
{
    private readonly Lock _gate = new();
    private MpvFrameGrabber? _grabber;
    private Task? _open;
    private bool _disposed;

    public long LastReadBytes => _grabber?.BytesRead ?? -1;

    public async Task<VideoFrame> GetAsync(TimeSpan position, CancellationToken ct)
    {
        MpvFrameGrabber grabber;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            grabber = _grabber ??= create();
            _open ??= grabber.OpenAsync(stream, headers, CancellationToken.None);
        }
        await _open.WaitAsync(ct).ConfigureAwait(false);
        return await grabber.GrabAsync(position, width, ct).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        MpvFrameGrabber? grabber;
        lock (_gate)
        {
            _disposed = true;
            grabber = _grabber;
        }
        return grabber?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}

/// <summary>Cells of the server's trickplay tile sheets. Each sheet is fetched (with the token) and decoded once, and
/// kept in memory for this video only.</summary>
public sealed class ServerTileFrameSource(IMediaServer server, string itemId, string mediaSourceId, TrickplayManifest manifest)
    : IFrameSource
{
    private readonly Dictionary<int, Task<Bitmap>> _tiles = [];
    private long _lastRead;

    public long LastReadBytes => Interlocked.Read(ref _lastRead);

    public async Task<VideoFrame> GetAsync(TimeSpan position, CancellationToken ct)
    {
        var (tileIndex, x, y) = manifest.CellFor(position);
        Task<Bitmap> tile;
        lock (_tiles)
        {
            if (!_tiles.TryGetValue(tileIndex, out tile!) || tile.IsFaulted || tile.IsCanceled)
                _tiles[tileIndex] = tile = FetchAsync(tileIndex);
        }
        var sheet = await tile.WaitAsync(ct).ConfigureAwait(false);
        return Crop(sheet, position, x, y);
    }

    private async Task<Bitmap> FetchAsync(int tileIndex)
    {
        var bytes = await server.GetTrickplayTileAsync(itemId, mediaSourceId, manifest.Width, tileIndex, CancellationToken.None)
            .ConfigureAwait(false);
        Interlocked.Exchange(ref _lastRead, bytes.Length);
        using var stream = new MemoryStream(bytes);
        return new Bitmap(stream);
    }

    /// <summary>One thumbnail out of a sheet, as BGRX rows. Sheets may end early (the last one is partly empty), so the
    /// cell is clipped to the sheet.</summary>
    private VideoFrame Crop(Bitmap sheet, TimeSpan position, int x, int y)
    {
        var w = Math.Max(1, Math.Min(manifest.Width, sheet.PixelSize.Width - x));
        var h = Math.Max(1, Math.Min(manifest.Height, sheet.PixelSize.Height - y));
        var stride = w * 4;
        var pixels = new byte[stride * h];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            sheet.CopyPixels(new PixelRect(x, y, w, h), handle.AddrOfPinnedObject(), pixels.Length, stride);
        }
        finally
        {
            handle.Free();
        }
        if (sheet.Format is { } format && format == PixelFormat.Rgba8888)
            for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        return new VideoFrame(position, w, h, stride, pixels);
    }

    public async ValueTask DisposeAsync()
    {
        Task<Bitmap>[] tiles;
        lock (_tiles) tiles = [.. _tiles.Values];
        foreach (var tile in tiles)
        {
            try
            {
                (await tile.ConfigureAwait(false)).Dispose();
            }
            catch (Exception)
            {
                // A sheet that never arrived has nothing to free.
            }
        }
    }
}
