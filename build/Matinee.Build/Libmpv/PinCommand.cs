using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Matinee.Build.Libmpv;

internal interface IGitRemote
{
    /// <summary>The commit a ref (branch, tag or "HEAD") points at on the remote, or null when there's no such ref.</summary>
    string? ResolveCommit(string repo, string gitRef);

    /// <summary>The commit a ref pointed at on the remote at <paramref name="asOf"/> (the last first-parent commit at
    /// or before it), or null.</summary>
    string? ResolveCommitAsOf(string repo, string gitRef, DateTimeOffset asOf);

    /// <summary>Whether the repository has submodules at that commit.</summary>
    bool HasSubmodules(string repo, string commit);
}

internal interface IDownloader
{
    Task<string> Sha256Async(string url);
}

/// <summary>
/// The libmpv-pin command: resolves every target of a (patched) shinchiro recipe to an exact source and writes pins.json.
/// Git branches and tags become the commit they point at now; archives keep a SHA-256 the recipe already gives, otherwise
/// they're downloaded once and hashed. Run when bumping libmpv; the build itself never resolves anything.
/// </summary>
internal static partial class PinCommand
{
    public const string RecipeRepository = "https://github.com/shinchiro/mpv-winbuild-cmake";

    public static void Run(string recipeDir, string recipeCommit, string outFile, IGitRemote git, IDownloader http, TextWriter log,
        DateTimeOffset? asOf = null)
    {
        var packages = new SortedDictionary<string, PackagePin>(StringComparer.Ordinal);
        foreach (var p in Recipe.Read(recipeDir))
        {
            if (packages.ContainsKey(p.Name)) throw new BuildFailure($"{p.File}: target '{p.Name}' is declared twice in the recipe");
            packages[p.Name] = p.GitRepository is not null ? PinGit(p, git, asOf) : PinArchive(p, http);
            log.WriteLine($"pinned {p.Name}");
        }
        var recipe = new RecipePin { Repository = RecipeRepository, Commit = recipeCommit, AsOf = asOf?.ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture) };
        new Pins { Recipe = recipe, Packages = packages }.Save(outFile);
        log.WriteLine($"{outFile}: {packages.Count} sources");
    }

    private static PackagePin PinGit(RecipePackage p, IGitRemote git, DateTimeOffset? asOf)
    {
        var tag = p.GitTag;
        var gitRef = tag ?? "HEAD";
        var commit = tag is not null && FullCommit().IsMatch(tag) ? tag
            : (asOf is { } date ? git.ResolveCommitAsOf(p.GitRepository!, gitRef, date) : git.ResolveCommit(p.GitRepository!, gitRef))
            ?? throw new BuildFailure($"{p.File}: {p.Name}: can't resolve '{tag ?? "HEAD"}' in {p.GitRepository}");
        return new PackagePin
        {
            Group = p.Group, Type = PackagePin.Git, Url = p.GitRepository!, Tag = tag is not null && FullCommit().IsMatch(tag) ? null : tag,
            Commit = commit, Submodules = p.Submodules && git.HasSubmodules(p.GitRepository!, commit),
        };
    }

    private static PackagePin PinArchive(RecipePackage p, IDownloader http)
    {
        var given = p.UrlHash is { } h && h.StartsWith("SHA256=", StringComparison.OrdinalIgnoreCase) ? h[7..].ToLowerInvariant() : null;
        string sha256;
        try
        {
            sha256 = given ?? http.Sha256Async(p.Url!).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            throw new BuildFailure($"{p.File}: {p.Name}: can't download {p.Url}: {e.Message}");
        }
        return new PackagePin { Group = p.Group, Type = PackagePin.Archive, Url = p.Url!, Sha256 = sha256 };
    }

    [GeneratedRegex("^[0-9a-f]{40}$")]
    private static partial Regex FullCommit();
}

/// <summary>Resolves refs with <c>git ls-remote</c>; checks for submodules by fetching just that commit's .gitmodules.</summary>
internal sealed class GitRemote : IGitRemote
{
    public string? ResolveCommit(string repo, string gitRef)
    {
        // Peeled tags (^{}) first: an annotated tag's own object isn't a commit.
        var lines = Git("ls-remote", repo, gitRef, gitRef + "^{}").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var exact = lines.Select(l => l.Split('\t')).Where(f => f.Length == 2).ToList();
        return exact.FirstOrDefault(f => f[1].EndsWith("^{}", StringComparison.Ordinal))?[0]
            ?? exact.FirstOrDefault(f => f[1] == gitRef || f[1] == $"refs/heads/{gitRef}" || f[1] == $"refs/tags/{gitRef}")?[0];
    }

    public string? ResolveCommitAsOf(string repo, string gitRef, DateTimeOffset asOf)
    {
        // Commits only (tree:0), so even FFmpeg's history is a few MB.
        var dir = Directory.CreateTempSubdirectory("matinee-pin-").FullName;
        try
        {
            Git("-C", dir, "init", "-q", "--bare");
            Git("-C", dir, "fetch", "-q", "--filter=tree:0", repo, gitRef);
            var before = asOf.ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
            var commit = Git("-C", dir, "rev-list", "-1", "--first-parent", $"--before={before}", "FETCH_HEAD").Trim();
            return commit.Length == 40 ? commit : null;
        }
        finally
        {
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, recursive: true);
        }
    }

    public bool HasSubmodules(string repo, string commit)
    {
        var dir = Directory.CreateTempSubdirectory("matinee-pin-").FullName;
        try
        {
            Git("-C", dir, "init", "-q");
            Git("-C", dir, "fetch", "-q", "--depth=1", "--filter=blob:none", repo, commit);
            return Git("-C", dir, "ls-tree", "--name-only", "FETCH_HEAD", ".gitmodules").Trim().Length > 0;
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Runs git, retrying twice: pinning makes a few hundred requests to GitHub, and one dropped connection
    /// shouldn't fail the whole run.</summary>
    private static string Git(params string[] args)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return GitOnce(args);
            }
            catch (BuildFailure) when (attempt < 3)
            {
                Thread.Sleep(TimeSpan.FromSeconds(10 * attempt));
            }
        }
    }

    private static string GitOnce(params string[] args)
    {
        var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new BuildFailure($"git {string.Join(' ', args)} failed: {stderr.Result.Trim()}");
        return stdout;
    }
}

internal sealed class HttpDownloader : IDownloader, IDisposable
{
    // Some mirrors (ftp.gnu.org) refuse requests without a User-Agent. Addresses are tried IPv4 first, then each in
    // turn: build machines (WSL, CI) often resolve IPv6 addresses they have no route to.
    private readonly HttpClient _http = new(new SocketsHttpHandler { ConnectCallback = ConnectAsync })
    {
        Timeout = TimeSpan.FromMinutes(15),
        DefaultRequestHeaders = { { "User-Agent", "matinee-build" } },
    };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var addresses = await System.Net.Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
        Exception? last = null;
        foreach (var address in addresses.OrderBy(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 0 : 1))
        {
            var socket = new System.Net.Sockets.Socket(address.AddressFamily, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(address, context.DnsEndPoint.Port, ct).ConfigureAwait(false);
                return new System.Net.Sockets.NetworkStream(socket, ownsSocket: true);
            }
            catch (System.Net.Sockets.SocketException e)
            {
                socket.Dispose();
                last = e;
            }
        }
        throw last ?? new IOException($"no address for {context.DnsEndPoint.Host}");
    }

    public async Task<string> Sha256Async(string url)
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream).ConfigureAwait(false));
    }

    public void Dispose() => _http.Dispose();
}
