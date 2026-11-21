using System.Diagnostics;
using SharpCompress.Archives;

namespace Matinee.Build;

/// <param name="AssetsDir">Takes the assets from a local folder instead of downloading them.</param>
/// <param name="DownloadBase">Where release assets are served over HTTPS (tests point it at a local server).</param>
/// <param name="GhPath">The gh executable; null looks for gh on PATH.</param>
/// <param name="WithSources">Also fetch the libmpv source archives into lib/mpv/source/ (nothing in the build needs them).</param>
internal sealed record FetchOptions(
    string Platform,
    string Manifest,
    string Root,
    string? AssetsDir = null,
    string DownloadBase = "https://github.com",
    string? GhPath = null,
    bool WithSources = false);

/// <summary>
/// Fetches the pinned build dependencies (libmpv and its source archives) into lib/. For the chosen platform, every file
/// and archive is taken from the repository's dependency release, checked against its SHA-256, and put where the build
/// expects it. Files already in place with the right hash are left alone, so a second run (or a warm CI cache) does
/// nothing. Nothing is written to its final place before it is verified.
/// Downloads use `gh release download` when gh is available (it works while the repository is private; CI sets
/// GH_TOKEN), otherwise, or when gh fails, plain HTTPS.
/// </summary>
internal static class FetchDeps
{
    public static async Task RunAsync(FetchOptions options, TextWriter log)
    {
        var root = Path.GetFullPath(options.Root);
        var deps = DepsManifest.Load(options.Manifest);
        var pin = deps.Pin(options.Platform, options.Manifest);
        var download = Path.Combine(root, "lib", "mpv", "_download");
        var gh = options.GhPath ?? Files.FindTool("gh");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };

        string Target(string relative) => Path.GetFullPath(Path.Combine(root, relative));

        // The verified local copy of a release asset, fetched when it's missing or its hash is wrong.
        async Task<string> GetAsset(string name, string sha256)
        {
            var cached = Path.Combine(download, name);
            if (Files.IsPinned(cached, sha256)) return cached;
            Directory.CreateDirectory(download);
            if (File.Exists(cached)) File.Delete(cached);

            if (options.AssetsDir is not null)
            {
                var source = Path.Combine(options.AssetsDir, name);
                if (!File.Exists(source)) throw new BuildFailure($"{name} is not in {options.AssetsDir}");
                File.Copy(source, cached);
            }
            else
            {
                // gh first (it can read a private repository's releases); when it's missing, signed out or fails, HTTPS.
                var viaGh = false;
                if (gh is not null)
                {
                    log.WriteLine($"downloading {name} from {deps.Repository} release {pin.Release}");
                    var exit = RunGh(gh, ["release", "download", pin.Release, "-R", deps.Repository, "-p", name, "-D", download, "--clobber"]);
                    if (exit == 0 && File.Exists(cached)) viaGh = true;
                    else
                    {
                        log.WriteLine($"gh could not download {name} (exit {exit}); trying HTTPS");
                        if (File.Exists(cached)) File.Delete(cached);
                    }
                }
                if (!viaGh)
                {
                    var url = $"{options.DownloadBase}/{deps.Repository}/releases/download/{pin.Release}/{name}";
                    log.WriteLine($"downloading {url}");
                    try
                    {
                        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                        response.EnsureSuccessStatusCode();
                        await using var file = File.Create(cached);
                        await response.Content.CopyToAsync(file);
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
                    {
                        if (File.Exists(cached)) File.Delete(cached);
                        throw new BuildFailure($"could not download {name} from {url}: {e.Message}");
                    }
                }
            }

            if (!File.Exists(cached)) throw new BuildFailure($"{name} was not downloaded");
            var actual = Files.Sha256(cached);
            if (actual != sha256)
            {
                File.Delete(cached);
                throw new BuildFailure($"{name} has sha256 {actual}, expected the pinned {sha256}");
            }
            return cached;
        }

        foreach (var file in options.WithSources ? pin.Files : [])
        {
            var to = Target(file.To);
            if (Files.IsPinned(to, file.Sha256)) continue;
            Files.Install(await GetAsset(file.Name, file.Sha256), to);
            log.WriteLine($"fetched {file.To}");
        }

        if (options.WithSources && pin.Sources is { } sources)
        {
            // The manifest is pinned by hash in deps.json; every archive it lists is checked against it.
            var manifest = await GetAsset(sources.Manifest, sources.Sha256);
            foreach (var line in File.ReadAllLines(manifest).Where(l => l.Length > 0))
            {
                var parts = line.Split("  ", 2);
                if (parts.Length != 2 || parts[0].Length != 64) throw new BuildFailure($"{sources.Manifest}: bad line '{line}'");
                var to = Target($"lib/mpv/source/{parts[1]}");
                if (Files.IsPinned(to, parts[0])) continue;
                Files.Install(await GetAsset(parts[1], parts[0]), to);
                log.WriteLine($"fetched lib/mpv/source/{parts[1]}");
            }
        }

        foreach (var archive in pin.Archives)
        {
            var missing = archive.Extract.Where(e => !Files.IsPinned(Target(e.To), e.Sha256)).ToList();
            if (missing.Count == 0) continue;
            var local = await GetAsset(archive.Name, archive.Sha256);
            var temp = Path.Combine(root, "lib", ".fetch-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                // The pinned libmpv archive uses a 128 MB LZMA dictionary; SharpCompress caps it at 64 MB by default. The archive
                // has been verified against its pinned hash by now, so raising the cap is safe.
                SharpCompress.Common.DictionarySizeLimits.Lzma = SharpCompress.Common.DictionarySizeLimits.Lzma2 = 256L * 1024 * 1024;
                using var opened = ArchiveFactory.OpenArchive(local);
                foreach (var entry in missing)
                {
                    var found = opened.Entries.FirstOrDefault(e => !e.IsDirectory && Normalize(e.Key) == Normalize(entry.Path))
                        ?? throw new BuildFailure($"{entry.Path} is not in {archive.Name}");
                    var extracted = Path.Combine(temp, Path.GetRandomFileName());
                    await using (var from = found.OpenEntryStream())
                    await using (var to = File.Create(extracted))
                    {
                        await from.CopyToAsync(to);
                    }
                    var actual = Files.Sha256(extracted);
                    if (actual != entry.Sha256)
                        throw new BuildFailure($"{entry.Path} in {archive.Name} has sha256 {actual}, expected the pinned {entry.Sha256}");
                    Files.Install(extracted, Target(entry.To));
                    log.WriteLine($"fetched {entry.To}");
                }
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
            }
        }
        log.WriteLine($"dependencies for {options.Platform} are in place");
    }

    private static string Normalize(string? path) => (path ?? "").Replace('\\', '/').TrimStart('/');

    private static int RunGh(string gh, string[] args)
    {
        var psi = new ProcessStartInfo(gh) { UseShellExecute = false };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(psi)!;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return -1;
        }
    }
}
