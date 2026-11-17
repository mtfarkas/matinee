using System.Net;

namespace Matinee.App.Images;

/// <summary>
/// Downloads images once and keeps them on disk. Keys include the server's image tag, which changes when the art
/// does, so a cached file never needs revalidating. Concurrent callers for one key share one download; at most
/// <c>maxConcurrent</c> downloads run at once (the Pi is "modest at serving images"); a download is cancelled only
/// when every caller waiting for it has gone away (scrolled past).
/// </summary>
public sealed class DiskImageCache
{
    private readonly string _directory;
    private readonly HttpClient _http;
    private readonly long _capacity;
    private readonly SemaphoreSlim _downloads;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Download> _inFlight = [];
    private long _totalBytes = -1; // computed lazily on the first write

    public DiskImageCache(string directory, HttpClient http, long capacityBytes = 500L * 1024 * 1024, int maxConcurrent = 4)
    {
        _directory = directory;
        _http = http;
        _capacity = capacityBytes;
        _downloads = new SemaphoreSlim(maxConcurrent, maxConcurrent);
        Directory.CreateDirectory(directory);
    }

    /// <returns>The cached file's path, or null when the server has no such image or the download failed.</returns>
    public async Task<string?> GetFileAsync(Uri uri, string key, CancellationToken ct)
    {
        var path = PathFor(key);
        if (File.Exists(path))
        {
            Touch(path);
            return path;
        }

        Download download;
        lock (_gate)
        {
            if (!_inFlight.TryGetValue(key, out download!))
            {
                download = new Download();
                download.Task = RunAsync(uri, key, path, download.Cancellation.Token);
                _inFlight[key] = download;
            }
            download.Waiters++;
        }

        try
        {
            return await download.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                // The last waiter to leave before completion cancels the download.
                if (--download.Waiters == 0 && !download.Task.IsCompleted) download.Cancellation.Cancel();
            }
        }
    }

    private async Task<string?> RunAsync(Uri uri, string key, string path, CancellationToken ct)
    {
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await _downloads.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;
                await using (var file = File.Create(tmp))
                    await response.Content.CopyToAsync(file, ct).ConfigureAwait(false);
            }
            finally
            {
                _downloads.Release();
            }
            File.Move(tmp, path, overwrite: true);
            Added(new FileInfo(path).Length);
            return path;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null; // network failure or timeout: show the placeholder, try again next time
        }
        finally
        {
            TryDelete(tmp);
            lock (_gate) _inFlight.Remove(key);
        }
    }

    private void Added(long bytes)
    {
        lock (_gate)
        {
            if (_totalBytes < 0) _totalBytes = Files().Sum(f => f.Length) - bytes;
            _totalBytes += bytes;
            if (_totalBytes <= _capacity) return;
        }
        Evict();
    }

    /// <summary>Removes least-recently-accessed files until the cache is at 90 % of capacity.</summary>
    private void Evict()
    {
        var target = _capacity * 9 / 10;
        foreach (var file in Files().OrderBy(f => f.LastAccessTimeUtc))
        {
            lock (_gate)
            {
                if (_totalBytes <= target) return;
                _totalBytes -= file.Length;
            }
            TryDelete(file.FullName);
        }
    }

    private IEnumerable<FileInfo> Files() => new DirectoryInfo(_directory).EnumerateFiles("*.img");

    private string PathFor(string key)
    {
        var safe = string.Concat(key.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(_directory, safe + ".img");
    }

    private static void Touch(string path)
    {
        try
        {
            File.SetLastAccessTimeUtc(path, DateTime.UtcNow);
        }
        catch (IOException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private sealed class Download
    {
        public CancellationTokenSource Cancellation { get; } = new();
        public Task<string?> Task { get; set; } = null!;
        public int Waiters { get; set; }
    }
}
