using System.Net;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Matinee.App.Images;
using Matinee.Core;
using Matinee.Tests.Fakes;

namespace Matinee.App.Tests;

public sealed class ImageLoaderTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    // A 1x1 PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private sealed class PngServer : HttpMessageHandler
    {
        private int _requests;
        public int Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) });
        }
    }

    [AvaloniaFact]
    public async Task EvictedFileIsDownloadedAgain()
    {
        var http = new PngServer();
        var disk = new DiskImageCache(_dir.Path, new HttpClient(http));
        var deleted = false;
        // Evicted by another download right after it was found, before it's decoded.
        disk.AfterHit = path =>
        {
            if (deleted) return;
            deleted = true;
            File.Delete(path);
        };
        var loader = new ImageLoader(() => new FakeMediaServer(), disk,
            new DisplayTrackedCache<string, Bitmap>(10_000_000, b => b.PixelSize.Width * b.PixelSize.Height * 4L));

        var bitmap = await loader.AcquireAsync(new ImageRef("i1", ImageKind.Primary, "t1"), 160, CancellationToken.None);

        Assert.NotNull(bitmap);
        Assert.Equal(2, http.Requests);
    }
}
