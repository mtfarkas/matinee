using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Matinee.Build.Tests;

/// <summary>build/fetch-deps.ps1 against a local asset folder, under a root whose path has a space in it.</summary>
public sealed class FetchDepsTests : IDisposable
{
    private const string Zeros = "0000000000000000000000000000000000000000000000000000000000000000";
    private static readonly byte[] DllBytes = Encoding.ASCII.GetBytes("dll-v1");
    private static readonly byte[] SrcBytes = Encoding.ASCII.GetBytes("src");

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

    private string Manifest(string? archiveHash = null, string? dllHash = null)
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
                },
            },
        };
        var path = Path.Combine(_fixture, "manifest.json");
        File.WriteAllText(path, JsonSerializer.Serialize(manifest));
        return path;
    }

    private (int ExitCode, string Output) Fetch(string manifest, string? assets = null) =>
        Script.Run("build/fetch-deps.ps1", "-Manifest", manifest, "-Root", _root, "-AssetsDir", assets ?? _assets);

    private void Place(string path, byte[] bytes)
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
        var (code, output) = Fetch(Manifest());

        Assert.True(code == 0, output);
        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
        Assert.Equal(SrcBytes, File.ReadAllBytes(Src));
        AssertNoTempLeft();
    }

    [Fact]
    public void PresentFilesAreSkipped()
    {
        Place(Dll, DllBytes);
        Place(Src, SrcBytes);

        var (code, output) = Fetch(Manifest(), _empty);

        Assert.True(code == 0, output);
    }

    [Fact]
    public void WrongExistingFileIsReplaced()
    {
        Place(Dll, Encoding.ASCII.GetBytes("stale"));

        var (code, output) = Fetch(Manifest());

        Assert.True(code == 0, output);
        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
    }

    [Fact]
    public void CorruptCachedArchiveIsRefetched()
    {
        var full = File.ReadAllBytes(Path.Combine(_assets, "fake.zip"));
        Place(Path.Combine(_root, "lib", "mpv", "_download", "fake.zip"), full[..(full.Length / 2)]);

        var (code, output) = Fetch(Manifest());

        Assert.True(code == 0, output);
        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
    }

    [Fact]
    public void ArchiveHashMismatchFailsAndLeavesNothing()
    {
        var (code, output) = Fetch(Manifest(archiveHash: Zeros));

        Assert.NotEqual(0, code);
        Assert.Contains("fake.zip", output);
        Assert.False(File.Exists(Dll));
        AssertNoTempLeft();
    }

    [Fact]
    public void ExtractedFileHashMismatchFails()
    {
        var (code, output) = Fetch(Manifest(dllHash: Zeros));

        Assert.NotEqual(0, code);
        Assert.Contains("libmpv-2.dll", output);
        Assert.False(File.Exists(Dll));
        AssertNoTempLeft();
    }

    [Fact]
    public async Task GhFailureFallsBackToHttps()
    {
        // gh on PATH but not signed in (it exits nonzero): the assets come over plain HTTPS instead.
        var tools = Directory.CreateDirectory(Path.Combine(_fixture, "tools")).FullName;
        File.WriteAllText(Path.Combine(tools, "gh.cmd"), "@exit /b 1\r\n");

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

        var environment = new Dictionary<string, string> { ["PATH"] = tools + ";" + Environment.GetEnvironmentVariable("PATH") };
        var (code, output) = Script.RunWith(environment, "build/fetch-deps.ps1",
            "-Manifest", Manifest(), "-Root", _root, "-DownloadBase", prefix.TrimEnd('/'));
        http.Stop();
        await server;

        Assert.True(code == 0, output);
        Assert.Equal(DllBytes, File.ReadAllBytes(Dll));
        Assert.Equal(SrcBytes, File.ReadAllBytes(Src));
        Assert.Contains("/example/none/releases/download/deps-test/fake.zip", served);
    }

    [Fact]
    public void MissingAssetFailsNamingIt()
    {
        Place(Src, SrcBytes);

        var (code, output) = Fetch(Manifest(), _empty);

        Assert.NotEqual(0, code);
        Assert.Contains("fake.zip", output);
    }
}
