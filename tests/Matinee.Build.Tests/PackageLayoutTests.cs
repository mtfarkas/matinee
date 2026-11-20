using System.IO.Compression;
using Matinee.Build;
using Matinee.Update;

namespace Matinee.Build.Tests;

/// <summary>The package folder gets a file list written last, and its zip keeps everything under a top-level Matinee/ folder.</summary>
public sealed class PackageLayoutTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee layout " + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Folder()
    {
        var folder = Path.Combine(_dir, "pkg");
        Directory.CreateDirectory(Path.Combine(folder, "licenses"));
        File.WriteAllText(Path.Combine(folder, "Matinee.exe"), "exe");
        File.WriteAllText(Path.Combine(folder, "Matinee.Updater.exe"), "updater");
        File.WriteAllText(Path.Combine(folder, "licenses", "a.txt"), "a");
        return folder;
    }

    [Fact]
    public void FileListListsEveryFileButItself()
    {
        var folder = Folder();

        PackageLayout.WriteFileList(folder, "0.6.0");
        PackageLayout.WriteFileList(folder, "0.6.0"); // a second write must not list the first

        var list = FileList.Read(Path.Combine(folder, FileList.Name));
        Assert.Equal("0.6.0", list.Version.ToString());
        Assert.Equal(["Matinee.Updater.exe", "Matinee.exe", "licenses/a.txt"], list.Files);
    }

    [Fact]
    public void ZipHasTopLevelMatineeFolder()
    {
        var folder = Folder();
        PackageLayout.WriteFileList(folder, "0.6.0");
        var zip = Path.Combine(_dir, "out.zip");

        PackageLayout.Zip(folder, zip);

        using var archive = ZipFile.OpenRead(zip);
        var names = archive.Entries.Select(e => e.FullName).Where(n => !n.EndsWith('/')).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Matinee/Matinee.Updater.exe", "Matinee/Matinee.exe", "Matinee/licenses/a.txt", "Matinee/matinee-files.txt"], names);
        Assert.All(archive.Entries, e => Assert.StartsWith("Matinee/", e.FullName));
    }
}
