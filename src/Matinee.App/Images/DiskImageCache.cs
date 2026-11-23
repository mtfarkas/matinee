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
    private bool _evicting;

    public DiskImageCache(string directory, HttpClient http, long capacityBytes = 500L * 1024 * 1024, int maxConcurrent = 4)
    {
        _directory = directory;
        _http = http;
        _capacity = capacityBytes;
        _downloads = new SemaphoreSlim(maxConcurrent, maxConcurrent);
        Directory.CreateDirectory(directory);
    }

    /// <summary>The bytes the cache believes it holds (tests).</summary>
    internal long TrackedBytes
    {
        get { lock (_gate) return _totalBytes; }
    }

    /// <summary>Called with the path just before <see cref="GetFileAsync"/> returns one (tests: evict it there).</summary>
    internal Action<string>? AfterHit { get; set; }

    /// <summary>Awaited with the final path once a download is written, just before it moves into place (tests).</summary>
    internal Func<string, Task>? BeforeMove { get; set; }

    /// <summary>Called once a download has finished, cleanup included, whether it landed, failed or was cancelled
    /// (tests).</summary>
    internal Action? AfterDownload { get; set; }

    /// <summary>Called as an eviction starts, outside the gate (tests: make it fail).</summary>
    internal Action? BeforeEvict { get; set; }

    /// <summary>Called with a file's path just before an eviction deletes it, outside the gate (tests).</summary>
    internal Action<string>? BeforeEvictDelete { get; set; }

    /// <returns>The cached file's path, or null when the server has no such image or the download failed.</returns>
    public async Task<string?> GetFileAsync(Uri uri, string key, CancellationToken ct)
    {
        var path = PathFor(key);
        if (File.Exists(path))
        {
            Touch(path);
            AfterHit?.Invoke(path);
            return path;
        }

        Download download;
        lock (_gate)
        {
            // A download whose last waiter left (scrolled past) is being cancelled: never join it, start afresh.
            if (!_inFlight.TryGetValue(key, out download!) || download.Cancellation.IsCancellationRequested)
            {
                download = new Download();
                // Registered before it starts, so its cleanup (even a synchronous one) finds it.
                _inFlight[key] = download;
                download.Task = RunAsync(uri, key, path, download);
            }
            download.Waiters++;
        }

        string? result;
        try
        {
            result = await download.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                // The last waiter to leave before completion cancels the download.
                if (--download.Waiters == 0 && !download.Finished) download.Cancellation.Cancel();
            }
        }
        if (result is not null) AfterHit?.Invoke(result);
        return result;
    }

    private async Task<string?> RunAsync(Uri uri, string key, string path, Download download)
    {
        var ct = download.Cancellation.Token;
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
            if (BeforeMove is { } beforeMove) await beforeMove(path).ConfigureAwait(false);
            if (MovedIntoPlace(tmp, path)) TryEvict();
            return path;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException
                                  || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null; // network failure, timeout or an unwritable cache: show the placeholder, try again next time
        }
        finally
        {
            TryDelete(tmp);
            lock (_gate)
            {
                // A newer download of the same key may have replaced this one (it was cancelled): leave that one.
                if (_inFlight.TryGetValue(key, out var current) && current == download) _inFlight.Remove(key);
                download.Finished = true;
            }
            download.Cancellation.Dispose();
            AfterDownload?.Invoke();
        }
    }

    /// <summary>Moves the file in and counts it, as one step: the first count (a directory scan) then sees exactly
    /// the files counted so far, so none is counted twice. A file it replaces (the same image, downloaded again after
    /// a cancelled download still landed) stops counting.</summary>
    /// <returns>True when the cache is over capacity.</returns>
    private bool MovedIntoPlace(string tmp, string path)
    {
        lock (_gate)
        {
            var replaced = new FileInfo(path) is { Exists: true } existing ? existing.Length : 0;
            File.Move(tmp, path, overwrite: true);
            var bytes = new FileInfo(path).Length;
            if (_totalBytes < 0) _totalBytes = Files().Sum(f => f.Length) - bytes;
            else _totalBytes -= replaced;
            _totalBytes += bytes;
            return _totalBytes > _capacity;
        }
    }

    /// <summary>Eviction is best effort: the file that went over capacity is already in place and is returned either way;
    /// a failed eviction is tried again by the next download that goes over.</summary>
    private void TryEvict()
    {
        try
        {
            Evict();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Removes least-recently-accessed files until the cache is at 90 % of capacity. One evictor at a time: a
    /// second call while one runs returns at once, and the running one checks again before it stops, so what was added
    /// meanwhile is covered.</summary>
    private void Evict()
    {
        lock (_gate)
        {
            if (_evicting) return;
            _evicting = true;
        }
        try
        {
            BeforeEvict?.Invoke();
            var target = _capacity * 9 / 10;
            while (true)
            {
                var deleted = false;
                foreach (var file in Files().OrderBy(f => f.LastAccessTimeUtc))
                {
                    lock (_gate)
                        if (_totalBytes <= target) break;
                    BeforeEvictDelete?.Invoke(file.FullName);
                    // Measured, deleted and uncounted as one step under the gate (a delete is cheap): a download of the
                    // same image landing meanwhile (MovedIntoPlace, also under the gate) is then counted exactly once,
                    // whichever goes first, and the listed size, which may be stale, is never used.
                    lock (_gate)
                    {
                        var current = new FileInfo(file.FullName);
                        if (!current.Exists) continue;
                        var length = current.Length;
                        if (!TryDelete(current.FullName)) continue;
                        deleted = true;
                        _totalBytes -= length;
                    }
                }
                lock (_gate)
                {
                    // Nothing more can go (every file is in use): stop rather than spin.
                    if (_totalBytes <= _capacity || !deleted)
                    {
                        _evicting = false;
                        return;
                    }
                }
            }
        }
        catch
        {
            lock (_gate) _evicting = false;
            throw;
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <returns>False when the file is still there (in use, or access denied).</returns>
    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed class Download
    {
        public CancellationTokenSource Cancellation { get; } = new();
        public Task<string?> Task { get; set; } = null!;
        public int Waiters { get; set; }
        /// <summary>Set (under the gate) when the download has cleaned up; its cancellation source is then disposed.</summary>
        public bool Finished { get; set; }
    }
}
