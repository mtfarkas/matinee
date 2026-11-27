using System.IO.Compression;
using System.Security.Cryptography;
using Matinee.Update;

namespace Matinee.Update.Tests;

public sealed class PackageCheckTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-pc-" + Guid.NewGuid().ToString("N"));

    public PackageCheckTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string MakeZip(params (string Entry, string Content)[] entries)
    {
        var path = Path.Combine(_root, $"pkg-{Guid.NewGuid():N}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, content) in entries)
        {
            var e = zip.CreateEntry(entry);
            using var writer = new StreamWriter(e.Open());
            writer.Write(content);
        }
        return path;
    }

    private string GoodZip(string version) => MakeZip(
        ("Matinee/Matinee.exe", "exe"),
        ("Matinee/lib/a.dll", "dll"),
        ("Matinee/" + FileList.Name, $"version={version}\nMatinee.exe\nlib/a.dll\n"));

    private string InstallPath(string name = "Matinee") => Path.Combine(_root, "apps", name);

    [Fact]
    public void VerifyRejectsWrongSizeAndWrongHash()
    {
        var zip = GoodZip("0.7.0");
        var bytes = File.ReadAllBytes(zip);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));

        PackageCheck.Verify(zip, new ManifestPackage("p.zip", bytes.Length, hash));

        var size = Assert.Throws<UpdateCheckException>(() =>
            PackageCheck.Verify(zip, new ManifestPackage("p.zip", bytes.Length + 1, hash)));
        Assert.Equal("package", size.Message);
        var sha = Assert.Throws<UpdateCheckException>(() =>
            PackageCheck.Verify(zip, new ManifestPackage("p.zip", bytes.Length, new string('0', 64))));
        Assert.Equal("package", sha.Message);
    }

    [Fact]
    public void OpenVerifiedRejectsWrongSizeAndWrongHash()
    {
        var zip = GoodZip("0.7.0");
        var bytes = File.ReadAllBytes(zip);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));

        Assert.Equal("package", Assert.Throws<UpdateCheckException>(() =>
            PackageCheck.OpenVerified(zip, new ManifestPackage("p.zip", bytes.Length + 1, hash))).Message);
        Assert.Equal("package", Assert.Throws<UpdateCheckException>(() =>
            PackageCheck.OpenVerified(zip, new ManifestPackage("p.zip", bytes.Length, new string('0', 64)))).Message);
        Assert.Equal("package", Assert.Throws<UpdateCheckException>(() =>
            PackageCheck.OpenVerified(Path.Combine(_root, "missing.zip"), new ManifestPackage("p.zip", 1, hash))).Message);
    }

    [WindowsFact]
    public void AVerifiedPackageCantBeWrittenWhileHeldOnWindows()
    {
        var zip = GoodZip("0.7.0");
        var bytes = File.ReadAllBytes(zip);
        var expected = new ManifestPackage("p.zip", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));

        using var package = PackageCheck.OpenVerified(zip, expected);

        Assert.Throws<IOException>(() => File.WriteAllBytes(zip, [1, 2, 3]));
        Assert.Throws<IOException>(() => File.Delete(zip));
    }

}
