using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Matinee.Build;

namespace Matinee.Build.Tests;

/// <summary>The fetch-deps command against a local asset folder, under a root whose path has a space in it.</summary>
public sealed class FetchDepsTests : IDisposable
{
    private const string Zeros = "0000000000000000000000000000000000000000000000000000000000000000";
    private static readonly byte[] DllBytes = Encoding.ASCII.GetBytes("dll-v1");
    private static readonly byte[] SrcBytes = Encoding.ASCII.GetBytes("src");
    private static readonly byte[] ExtraBytes = Encoding.ASCII.GetBytes("extra source");

    private readonly string _fixture = Path.Combine(Path.GetTempPath(), "matinee fetch " + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _assets;
    private readonly string _empty;
    private readonly string _zipHash;

    public FetchDepsTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_fixture, "repo root")).FullName;
        _assets = Directory.CreateDirectory(Path.Combine(_fixture, "assets")).FullName;
        _empty = Directory.CreateDirectory(Path.Combine(_fixture, "empty")).FullName;

        var zip = Path.Combine(_assets, "fake.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var entry = archive.CreateEntry("libmpv-2.dll").Open())
        {
            entry.Write(DllBytes);
        }
        File.WriteAllBytes(Path.Combine(_assets, "src.tar.gz"), SrcBytes);
        _zipHash = Hash(File.ReadAllBytes(zip));
    }

    public void Dispose()
    {
        if (Directory.Exists(_fixture)) Directory.Delete(_fixture, recursive: true);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private string Dll => Path.Combine(_root, "lib", "mpv", "libmpv-2.dll");
    private string Src => Path.Combine(_root, "lib", "mpv", "source", "src.tar.gz");

    private string Manifest(string? archiveHash = null, string? dllHash = null, object? sources = null)
    {
        var manifest = new
        {
            repository = "example/none",
            platforms = new Dictionary<string, object>
            {
                ["win-x64"] = new
                {
                    release = "deps-test",
                    archives = new[]
                    {
                        new
                        {
                            name = "fake.zip",
                            sha256 = archiveHash ?? _zipHash,
                            extract = new[] { new { path = "libmpv-2.dll", to = "lib/mpv/libmpv-2.dll", sha256 = dllHash ?? Hash(DllBytes) } },
                        },
                    },
                    files = new[] { new { name = "src.tar.gz", sha256 = Hash(SrcBytes), to = "lib/mpv/source/src.tar.gz" } },
                    sources,
                },
            },
        };
        var path = Path.Combine(_fixture, "manifest.json");
        File.WriteAllText(path, JsonSerializer.Serialize(manifest));
        return path;
    }

    /// <summary>Runs the command; returns its log, or throws <see cref="BuildFailure"/> as the command would exit nonzero.</summary>
    private static string Run(FetchOptions options)
    {
        var log = new StringWriter();
        FetchDeps.RunAsync(options, log).GetAwaiter().GetResult();
        return log.ToString();
    }

    private string Fetch(string manifest, string? assets = null, bool withSources = true) =>
        Run(new FetchOptions("win-x64", manifest, _root, AssetsDir: assets ?? _assets, WithSources: withSources));

    /// <summary>A source manifest (SHA256SUMS) in the assets listing one more source archive; returns its hash.</summary>
    private string SourceManifest(string listedHashOfExtra)
    {
        File.WriteAllBytes(Path.Combine(_assets, "extra.tar.gz"), ExtraBytes);
        var sums = $"{listedHashOfExtra}  extra.tar.gz\n";
        File.WriteAllText(Path.Combine(_assets, "SHA256SUMS"), sums);
        return Hash(Encoding.ASCII.GetBytes(sums));
    }

    private string Extra => Path.Combine(_root, "lib", "mpv", "source", "extra.tar.gz");

    [Fact]
    public void FetchDeps_NoSourcesByDefault()
    {
        var manifestHash = SourceManifest(Hash(ExtraBytes));
        Fetch(Manifest(sources: new { manifest = "SHA256SUMS", sha256 = manifestHash }), withSources: false);

        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
        Assert.False(File.Exists(Src));
        Assert.False(File.Exists(Extra));
    }

    [Fact]
    public void FetchDeps_WithSourcesChecksManifestThenFiles()
    {
        var manifestHash = SourceManifest(Hash(ExtraBytes));
        Fetch(Manifest(sources: new { manifest = "SHA256SUMS", sha256 = manifestHash }));

        Assert.Equal(ExtraBytes, File.ReadAllBytes(Extra));
        Assert.Equal(SrcBytes, File.ReadAllBytes(Src));
    }

    [Fact]
    public void FetchDeps_WithSourcesRejectsTamperedManifest()
    {
        var manifestHash = SourceManifest(Hash(ExtraBytes));
        File.AppendAllText(Path.Combine(_assets, "SHA256SUMS"), $"{Hash(ExtraBytes)}  evil.tar.gz\n");

        var failure = Assert.Throws<BuildFailure>(() => Fetch(Manifest(sources: new { manifest = "SHA256SUMS", sha256 = manifestHash })));
        Assert.Contains("SHA256SUMS", failure.Message);
        Assert.False(File.Exists(Extra));
    }

    [Fact]
    public void FetchDeps_WithSourcesRejectsArchiveNotMatchingManifest()
    {
        var manifestHash = SourceManifest(new string('0', 64));
        var failure = Assert.Throws<BuildFailure>(() => Fetch(Manifest(sources: new { manifest = "SHA256SUMS", sha256 = manifestHash })));
        Assert.Contains("extra.tar.gz", failure.Message);
    }

    private static void Place(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private void AssertNoTempLeft()
    {
        var lib = Path.Combine(_root, "lib");
        if (!Directory.Exists(lib)) return;
        Assert.Empty(Directory.GetDirectories(lib, ".fetch-*", SearchOption.AllDirectories));
    }

    [Fact]
    public void FetchPlacesVerifiedFiles()
    {
        Fetch(Manifest());

        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
        Assert.Equal(SrcBytes, File.ReadAllBytes(Src));
        AssertNoTempLeft();
    }

    [Fact]
    public void PresentFilesAreSkipped()
    {
        Place(Dll, DllBytes);
        Place(Src, SrcBytes);

        // The assets folder is empty: any attempt to fetch would fail.
        Fetch(Manifest(), _empty);
    }

    [Fact]
    public void WrongExistingFileIsReplaced()
    {
        Place(Dll, Encoding.ASCII.GetBytes("stale"));

        Fetch(Manifest());

        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
    }

    [Fact]
    public void CorruptCachedArchiveIsRefetched()
    {
        var full = File.ReadAllBytes(Path.Combine(_assets, "fake.zip"));
        Place(Path.Combine(_root, "lib", "mpv", "_download", "fake.zip"), full[..(full.Length / 2)]);

        Fetch(Manifest());

        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
    }

    [Fact]
    public void ArchiveHashMismatchFailsAndLeavesNothing()
    {
        var failure = Assert.Throws<BuildFailure>(() => Fetch(Manifest(archiveHash: Zeros)));

        Assert.Contains("fake.zip", failure.Message);
        Assert.False(File.Exists(Dll));
        AssertNoTempLeft();
    }

    [Fact]
    public void ExtractedFileHashMismatchFails()
    {
        var failure = Assert.Throws<BuildFailure>(() => Fetch(Manifest(dllHash: Zeros)));

        Assert.Contains("libmpv-2.dll", failure.Message);
        Assert.False(File.Exists(Dll));
        AssertNoTempLeft();
    }

    [Fact]
    public void MissingArchiveEntryFailsNamingIt()
    {
        var manifest = Path.Combine(_fixture, "manifest.json");
        File.WriteAllText(Manifest(), File.ReadAllText(Manifest()).Replace("\"path\":\"libmpv-2.dll\"", "\"path\":\"nope.dll\""));

        var failure = Assert.Throws<BuildFailure>(() => Fetch(manifest));

        Assert.Contains("nope.dll", failure.Message);
    }

    [Fact]
    public async Task GhFailureFallsBackToHttps()
    {
        // gh exists but is not signed in (it exits nonzero): the assets come over plain HTTPS instead.
        var gh = FakeFailingGh();

        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var prefix = $"http://localhost:{port}/";
        using var http = new System.Net.HttpListener();
        http.Prefixes.Add(prefix);
        http.Start();
        var served = new List<string>();
        var server = Task.Run(async () =>
        {
            while (http.IsListening)
            {
                System.Net.HttpListenerContext context;
                try { context = await http.GetContextAsync(); }
                catch (Exception) { return; }
                var path = context.Request.Url!.AbsolutePath;
                lock (served) served.Add(path);
                var file = Path.Combine(_assets, Path.GetFileName(path));
                if (path.StartsWith("/example/none/releases/download/deps-test/", StringComparison.Ordinal) && File.Exists(file))
                {
                    var bytes = await File.ReadAllBytesAsync(file);
                    await context.Response.OutputStream.WriteAsync(bytes);
                }
                else
                {
                    context.Response.StatusCode = 404;
                }
                context.Response.Close();
            }
        });

        var manifest = Manifest();
        var log = new StringWriter();
        try
        {
            await FetchDeps.RunAsync(new FetchOptions("win-x64", manifest, _root, DownloadBase: prefix.TrimEnd('/'), GhPath: gh, WithSources: true), log);
        }
        finally
        {
            http.Stop();
            await server;
        }

        Assert.Contains("trying HTTPS", log.ToString());
        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
        Assert.Equal(SrcBytes, File.ReadAllBytes(Src));
        Assert.Contains("/example/none/releases/download/deps-test/fake.zip", served);
    }

    [Fact]
    public void MissingAssetFailsNamingIt()
    {
        Place(Src, SrcBytes);

        var failure = Assert.Throws<BuildFailure>(() => Fetch(Manifest(), _empty));

        Assert.Contains("fake.zip", failure.Message);
    }

    /// <summary>An executable that behaves like a signed-out gh: it exits nonzero.</summary>
    private string FakeFailingGh()
    {
        var tools = Directory.CreateDirectory(Path.Combine(_fixture, "tools")).FullName;
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(tools, "gh.cmd");
            File.WriteAllText(cmd, "@exit /b 1\r\n");
            return cmd;
        }
        var sh = Path.Combine(tools, "gh");
        File.WriteAllText(sh, "#!/bin/sh\nexit 1\n");
        File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return sh;
    }
}
