using System.IO.Compression;
using System.Security.Cryptography;
using Matinee.Update;

namespace Matinee.Update.Tests;

public sealed class StagingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-st-" + Guid.NewGuid().ToString("N"));

    public StagingTests() => Directory.CreateDirectory(_root);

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

    /// <summary>Item 8: the bytes extracted are the bytes hashed, whatever happens to the path in between.</summary>
    [Trait("Job", "Windows")]
    [Fact]
    public void ExtractFromAVerifiedPackageUsesTheVerifiedBytes()
    {
        var zip = GoodZip("0.7.0");
        var bytes = File.ReadAllBytes(zip);
        var expected = new ManifestPackage("p.zip", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var evil = MakeZip(
            ("Matinee/Matinee.exe", "evil"),
            ("Matinee/lib/a.dll", "dll"),
            ("Matinee/" + FileList.Name, "version=0.7.0\nMatinee.exe\nlib/a.dll\n"));

        using var package = PackageCheck.OpenVerified(zip, expected);
        bool swapped;
        try
        {
            File.Move(evil, zip, overwrite: true);
            swapped = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            swapped = false; // Windows: nobody can replace the file while it's held
        }
        var staging = Staging.Extract(package, InstallPath(), new AppVersion(0, 7, 0));

        Assert.Equal("exe", File.ReadAllText(Path.Combine(staging, "Matinee.exe")));
        if (OperatingSystem.IsWindows()) Assert.False(swapped);
    }

    [Trait("Job", "Windows")]
    [Fact]
    public void AVerifiedPackageCantBeWrittenWhileHeldOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var zip = GoodZip("0.7.0");
        var bytes = File.ReadAllBytes(zip);
        var expected = new ManifestPackage("p.zip", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));

        using var package = PackageCheck.OpenVerified(zip, expected);

        Assert.Throws<IOException>(() => File.WriteAllBytes(zip, [1, 2, 3]));
        Assert.Throws<IOException>(() => File.Delete(zip));
    }

    [Fact]
    public void ExtractStripsTheTopLevelFolder()
    {
        var staging = Staging.Extract(GoodZip("0.7.0"), InstallPath(), new AppVersion(0, 7, 0));

        Assert.Equal(Path.Combine(_root, "apps", "Matinee.new-0.7.0"), staging);
        Assert.Equal("exe", File.ReadAllText(Path.Combine(staging, "Matinee.exe")));
        Assert.Equal("dll", File.ReadAllText(Path.Combine(staging, "lib", "a.dll")));
        Assert.False(Directory.Exists(Path.Combine(staging, "Matinee")));
    }

    [Theory]
    [InlineData("Matinee/../evil.txt")]
    [InlineData("evil.txt")]
    [InlineData("Other/evil.txt")]
    [InlineData("/etc/evil.txt")]
    [InlineData("Matinee/lib/../../evil.txt")]
    [InlineData("Matinee/..\\evil.txt")]
    public void ExtractRejectsZipSlip(string entry)
    {
        var zip = MakeZip(("Matinee/Matinee.exe", "x"), (entry, "bad"));
        var install = InstallPath();

        var e = Assert.Throws<UpdateCheckException>(() => Staging.Extract(zip, install, new AppVersion(0, 7, 0)));

        Assert.Equal("package", e.Message);
        Assert.False(File.Exists(Path.Combine(_root, "apps", "evil.txt")));
        Assert.False(Directory.Exists(Path.Combine(_root, "apps", "Matinee.new-0.7.0")));
    }

    [Fact]
    public void ExtractRejectsAPackageOfAnotherVersion()
    {
        var e = Assert.Throws<UpdateCheckException>(() =>
            Staging.Extract(GoodZip("0.6.9"), InstallPath(), new AppVersion(0, 7, 0)));

        Assert.Equal("package", e.Message);
        Assert.False(Directory.Exists(Path.Combine(_root, "apps", "Matinee.new-0.7.0")));
    }

    [Fact]
    public void ExtractRejectsAPackageWithoutTheExe()
    {
        var zip = MakeZip(("Matinee/" + FileList.Name, "version=0.7.0\n"));
        Assert.Throws<UpdateCheckException>(() => Staging.Extract(zip, InstallPath(), new AppVersion(0, 7, 0)));
    }

    [Fact]
    public void ExtractReplacesAStaleStagingFolder()
    {
        var stale = Path.Combine(_root, "apps", "Matinee.new-0.7.0");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, FileList.Name), "version=0.7.0\nMatinee.exe\n");
        File.WriteAllText(Path.Combine(stale, "leftover.txt"), "old crash");

        var staging = Staging.Extract(GoodZip("0.7.0"), InstallPath(), new AppVersion(0, 7, 0));

        Assert.Equal(stale, staging);
        Assert.False(File.Exists(Path.Combine(staging, "leftover.txt")));
        Assert.True(File.Exists(Path.Combine(staging, "Matinee.exe")));
    }

    [Fact]
    public void ExtractStagesBesideAFolderOfTheSameNameThatIsNotMatinees()
    {
        var foreign = Path.Combine(_root, "apps", "Matinee.new-0.7.0");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "notes.txt"), "mine");

        var staging = Staging.Extract(GoodZip("0.7.0"), InstallPath(), new AppVersion(0, 7, 0));

        Assert.Equal(foreign + "-2", staging);
        Assert.True(File.Exists(Path.Combine(staging, "Matinee.exe")));
        Assert.Equal(["notes.txt"], Directory.GetFileSystemEntries(foreign).Select(Path.GetFileName));
    }

    [Fact]
    public void ExtractRejectsAPackageMissingAFileOnItsList()
    {
        var zip = MakeZip(
            ("Matinee/Matinee.exe", "exe"),
            ("Matinee/" + FileList.Name, "version=0.7.0\nMatinee.exe\nlib/a.dll\n"));

        var e = Assert.Throws<UpdateCheckException>(() => Staging.Extract(zip, InstallPath(), new AppVersion(0, 7, 0)));

        Assert.Equal("package", e.Message);
        Assert.False(Directory.Exists(Path.Combine(_root, "apps", "Matinee.new-0.7.0")));
    }

    [Fact]
    public void ExtractRejectsAPackageWithAFileNotOnItsList()
    {
        var zip = MakeZip(
            ("Matinee/Matinee.exe", "exe"),
            ("Matinee/extra.dll", "unlisted"),
            ("Matinee/" + FileList.Name, "version=0.7.0\nMatinee.exe\n"));

        var e = Assert.Throws<UpdateCheckException>(() => Staging.Extract(zip, InstallPath(), new AppVersion(0, 7, 0)));

        Assert.Equal("package", e.Message);
        Assert.False(Directory.Exists(Path.Combine(_root, "apps", "Matinee.new-0.7.0")));
    }

    [Fact]
    public void ExtractStagesBesideAStaleFolderItCannotDelete()
    {
        var stale = Path.Combine(_root, "apps", "Matinee.new-0.7.0");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, FileList.Name), "version=0.7.0\nMatinee.exe\n");
        var tried = false;

        var staging = Staging.Extract(GoodZip("0.7.0"), InstallPath(), new AppVersion(0, 7, 0),
            _ =>
            {
                tried = true;
                throw new IOException("in use");
            });

        Assert.True(tried);

        Assert.Equal(stale + "-2", staging);
        Assert.True(File.Exists(Path.Combine(staging, "Matinee.exe")));
        Assert.True(Directory.Exists(stale));
    }
}
