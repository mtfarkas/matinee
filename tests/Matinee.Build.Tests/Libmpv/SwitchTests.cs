using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Matinee.Build.Libmpv;

namespace Matinee.Build.Tests.Libmpv;

/// <summary>libmpv-switch points build/deps.json and Matinee.Mpv.csproj at a newly published libmpv deps release.</summary>
public sealed class SwitchTests : IDisposable
{
    private static readonly byte[] DllBytes = Encoding.ASCII.GetBytes("new libmpv");
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee switch " + Guid.NewGuid().ToString("N"))).FullName;
    private readonly string _deps;
    private readonly string _csproj;
    private readonly string _sums;

    public SwitchTests()
    {
        _deps = Path.Combine(_dir, "deps.json");
        File.Copy(Repo.PathOf("build/deps.json"), _deps);
        _csproj = Path.Combine(_dir, "Matinee.Mpv.csproj");
        File.Copy(Repo.PathOf("src/Matinee.Mpv/Matinee.Mpv.csproj"), _csproj);
        _sums = Path.Combine(_dir, "SHA256SUMS");
        File.WriteAllText(_sums, $"{new string('a', 64)}  ffmpeg-0123456789ab.tar.gz\n");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private string Archive(string entryName)
    {
        var path = Path.Combine(_dir, "libmpv-20261121-x86_64.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using var entry = archive.CreateEntry(entryName).Open();
        entry.Write(DllBytes);
        return path;
    }

    [Fact]
    public void Switch_UpdatesManifestAndCsproj()
    {
        var archive = Archive("libmpv-2.dll");
        Switch.Run("deps-libmpv-20261121", archive, _sums, _deps, _csproj);

        using var doc = JsonDocument.Parse(File.ReadAllText(_deps));
        var pin = doc.RootElement.GetProperty("platforms").GetProperty("win-x64");
        Assert.Equal("deps-libmpv-20261121", pin.GetProperty("release").GetString());
        var only = Assert.Single(pin.GetProperty("archives").EnumerateArray());
        Assert.Equal("libmpv-20261121-x86_64.zip", only.GetProperty("name").GetString());
        Assert.Equal(Hash(File.ReadAllBytes(archive)), only.GetProperty("sha256").GetString());
        var dll = Assert.Single(only.GetProperty("extract").EnumerateArray());
        Assert.Equal(("libmpv-2.dll", "lib/mpv/libmpv-2.dll", Hash(DllBytes)),
            (dll.GetProperty("path").GetString(), dll.GetProperty("to").GetString(), dll.GetProperty("sha256").GetString()));
        Assert.Equal("SHA256SUMS", pin.GetProperty("sources").GetProperty("manifest").GetString());
        Assert.Equal(Hash(File.ReadAllBytes(_sums)), pin.GetProperty("sources").GetProperty("sha256").GetString());
        Assert.False(pin.TryGetProperty("files", out _));
        Assert.Equal("mtfarkas/matinee", doc.RootElement.GetProperty("repository").GetString());

        var csproj = File.ReadAllText(_csproj);
        Assert.Equal(Hash(DllBytes), Regex.Match(csproj, "<MpvDllSha256>([0-9a-f]{64})</MpvDllSha256>").Groups[1].Value);
    }

    [Fact]
    public void Switch_RejectsArchiveWithoutDll()
    {
        var archive = Archive("something-else.dll");
        Assert.Throws<BuildFailure>(() => Switch.Run("deps-libmpv-20261121", archive, _sums, _deps, _csproj));
        Assert.Equal(File.ReadAllText(Repo.PathOf("build/deps.json")), File.ReadAllText(_deps));
    }
}
