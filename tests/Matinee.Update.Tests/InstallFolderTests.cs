using System.Runtime.InteropServices;

namespace Matinee.Update.Tests;

public sealed class InstallFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-if-" + Guid.NewGuid().ToString("N"));

    public InstallFolderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                foreach (var d in Directory.EnumerateDirectories(_root, "*", SearchOption.AllDirectories).Append(_root))
                    File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Directory.Delete(_root, true);
        }
        catch (IOException) { }
    }

    private string MakeInstall(string name = "Matinee")
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "lib"));
        File.WriteAllText(Path.Combine(folder, "Matinee.exe"), "x");
        File.WriteAllText(Path.Combine(folder, "lib", "a.dll"), "y");
        FileList.Build(folder, new AppVersion(1, 2, 3)).Write(Path.Combine(folder, FileList.Name));
        return folder;
    }

    [Fact]
    public void CleanFolderIsMatinee()
    {
        var folder = MakeInstall();
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(folder));
        Assert.Equal(new AppVersion(1, 2, 3), InstallFolder.ReadList(folder)!.Version);
    }

    [Fact]
    public void ExtraFileMakesItMixed()
    {
        var folder = MakeInstall();
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "n");
        Assert.Equal(FolderKind.Mixed, InstallFolder.Inspect(folder));
    }

    [Fact]
    public void ExtraFileInSubfolderMakesItMixed()
    {
        var folder = MakeInstall();
        Directory.CreateDirectory(Path.Combine(folder, "other"));
        File.WriteAllText(Path.Combine(folder, "other", "mine.txt"), "n");
        Assert.Equal(FolderKind.Mixed, InstallFolder.Inspect(folder));
    }

    [Fact]
    public void EmptyDirectoriesAreIgnored()
    {
        var folder = MakeInstall();
        Directory.CreateDirectory(Path.Combine(folder, "empty"));
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(folder));
    }

    [Fact]
    public void NoListIsNotMatinee()
    {
        var folder = MakeInstall();
        File.Delete(Path.Combine(folder, FileList.Name));
        Assert.Equal(FolderKind.NotMatinee, InstallFolder.Inspect(folder));
        Assert.Null(InstallFolder.ReadList(folder));
    }

    [Fact]
    public void NoExeIsNotMatinee()
    {
        var folder = MakeInstall();
        File.Delete(Path.Combine(folder, "Matinee.exe"));
        Assert.Equal(FolderKind.NotMatinee, InstallFolder.Inspect(folder));
    }

    [Fact]
    public void MalformedListIsNotMatinee()
    {
        var folder = MakeInstall();
        File.WriteAllText(Path.Combine(folder, FileList.Name), "Matinee.exe\nversion=1.2.3\n");
        Assert.Null(InstallFolder.ReadList(folder));
        Assert.Equal(FolderKind.NotMatinee, InstallFolder.Inspect(folder));
        Assert.Throws<UpdateCheckException>(() => FileList.Read(Path.Combine(folder, FileList.Name)));

        File.WriteAllText(Path.Combine(folder, FileList.Name), "version=banana\nMatinee.exe\n");
        Assert.Null(InstallFolder.ReadList(folder));
        Assert.Throws<UpdateCheckException>(() => FileList.Read(Path.Combine(folder, FileList.Name)));
        Assert.Throws<UpdateCheckException>(() => FileList.Read(Path.Combine(folder, "nope.txt")));
    }

    [Fact]
    public void MissingFolderIsMissing()
    {
        Assert.Equal(FolderKind.Missing, InstallFolder.Inspect(Path.Combine(_root, "nope")));
        Assert.True(InstallFolder.IsEmptyOrMissing(Path.Combine(_root, "nope")));
    }

    [Fact]
    public void IsEmptyOrMissingSeesFilesAndFolders()
    {
        var folder = Path.Combine(_root, "e");
        Directory.CreateDirectory(folder);
        Assert.True(InstallFolder.IsEmptyOrMissing(folder));
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        Assert.False(InstallFolder.IsEmptyOrMissing(folder));
    }

    [Fact]
    public void FileListRoundTrips()
    {
        var folder = Path.Combine(_root, "rt");
        Directory.CreateDirectory(Path.Combine(folder, "b"));
        File.WriteAllText(Path.Combine(folder, "z.txt"), "1");
        File.WriteAllText(Path.Combine(folder, "B.txt"), "1");
        File.WriteAllText(Path.Combine(folder, "b", "c.txt"), "1");
        File.WriteAllText(Path.Combine(folder, FileList.Name), "stale");

        var built = FileList.Build(folder, new AppVersion(0, 7, 0));
        var path = Path.Combine(folder, FileList.Name);
        built.Write(path);
        var read = FileList.Read(path);

        Assert.Equal(new AppVersion(0, 7, 0), read.Version);
        Assert.Equal(new[] { "B.txt", "b/c.txt", "z.txt" }, read.Files);
        Assert.Equal(built.Files, read.Files);
    }

    [Fact]
    public void IsUnderTempMatchesSubfoldersOnly()
    {
        var temp = Path.Combine(_root, "Temp") + Path.DirectorySeparatorChar;
        Assert.True(InstallFolder.IsUnderTemp(Path.Combine(_root, "Temp", "x"), temp));
        Assert.False(InstallFolder.IsUnderTemp(Path.Combine(_root, "Temporary"), temp));
        Assert.True(InstallFolder.IsUnderTemp(Path.Combine(_root, "Temp"), temp));
        Assert.Equal(OperatingSystem.IsWindows(), InstallFolder.IsUnderTemp(Path.Combine(_root, "TEMP", "x"), temp));
    }

    [Fact]
    public void WritableFolderIsWritable()
    {
        var folder = Path.Combine(_root, "w");
        Directory.CreateDirectory(folder);
        Assert.True(InstallFolder.IsWritable(folder));
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }

    [Fact]
    public void MissingFolderUnderAWritableOneIsWritable()
    {
        // A fresh install to %LOCALAPPDATA%\Programs\Matinee, where Programs may not exist yet.
        var folder = Path.Combine(_root, "Programs", "Matinee");
        Assert.True(InstallFolder.IsWritable(folder));
        Assert.False(Directory.Exists(Path.Combine(_root, "Programs")));
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [SkippableOnWindowsFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void MissingFolderUnderAReadOnlyOneIsNotWritable()
    {
        var parent = Path.Combine(_root, "ro");
        Directory.CreateDirectory(parent);
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && Environment.UserName == "root") return;
        Assert.False(InstallFolder.IsWritable(Path.Combine(parent, "Programs", "Matinee")));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("/etc/x")]
    [InlineData("a/../b")]
    [InlineData("a//b")]
    [InlineData("./a")]
    [InlineData("C:\\x")]
    [InlineData("a\\b")]
    [InlineData("C:x")]
    public void EntriesThatEscapeTheFolderAreRejected(string entry)
    {
        var folder = MakeInstall();
        var list = Path.Combine(folder, FileList.Name);
        File.WriteAllText(list, "version=1.2.3\nMatinee.exe\n" + entry + "\n");
        Assert.Throws<UpdateCheckException>(() => FileList.Read(list));
        Assert.Null(InstallFolder.ReadList(folder));
    }

    [Fact]
    public void CrlfAndBomListsParse()
    {
        var folder = MakeInstall();
        var list = Path.Combine(folder, FileList.Name);
        File.WriteAllText(list, "version=1.2.3\r\nMatinee.exe\r\nlib/a.dll\r\n");
        Assert.Equal(new[] { "Matinee.exe", "lib/a.dll" }, FileList.Read(list).Files);
        File.WriteAllText(list, "version=1.2.3\nMatinee.exe\nlib/a.dll\n", new System.Text.UTF8Encoding(true));
        var read = FileList.Read(list);
        Assert.Equal(new AppVersion(1, 2, 3), read.Version);
        Assert.Equal(new[] { "Matinee.exe", "lib/a.dll" }, read.Files);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(folder));
    }

    [SkippableOnWindowsFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void UnreadableSubfolderIsNotMatinee()
    {
        var folder = MakeInstall();
        var sub = Path.Combine(folder, "lib");
        File.SetUnixFileMode(sub, UnixFileMode.None);
        try
        {
            if (Environment.UserName == "root") return;
            Assert.Equal(FolderKind.NotMatinee, InstallFolder.Inspect(folder));
        }
        finally
        {
            File.SetUnixFileMode(sub, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [SkippableOnWindowsFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void ReadOnlyFolderIsNotWritable()
    {
        var parent = Path.Combine(_root, "ro");
        var folder = Path.Combine(parent, "Matinee");
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        // Running as root bypasses the mode bits; nothing to assert then.
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && Environment.UserName == "root") return;
        Assert.False(InstallFolder.IsWritable(folder));
    }

    private string MakeInstalled(string parent)
    {
        var folder = Path.Combine(parent, "Matinee");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Matinee.exe"), "x");
        File.WriteAllText(Path.Combine(folder, InstallFolder.Uninstaller), "u");
        return folder;
    }

    [Fact]
    public void AFolderWithoutTheUninstallerIsPortable()
    {
        var folder = MakeInstall();
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, Path.Combine(_root, "temp")));
    }

    [Fact]
    public void AFolderUnderTempIsPortable()
    {
        // An installed copy zipped up and opened from the zip still has the uninstaller beside it.
        var temp = Path.Combine(_root, "temp");
        var folder = MakeInstalled(Path.Combine(temp, "unzipped"));
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, temp));
    }

    [Fact]
    public void AWritableInstalledFolderIsPerUser()
    {
        var folder = MakeInstalled(Path.Combine(_root, "Programs"));
        Assert.Equal(InstallKind.PerUser, InstallFolder.KindOf(folder, Path.Combine(_root, "temp")));
    }

    [SkippableOnWindowsFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void AReadOnlyInstalledFolderIsAllUsers()
    {
        var parent = Path.Combine(_root, "ro");
        var folder = MakeInstalled(parent);
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        // Running as root bypasses the mode bits; nothing to assert then.
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && Environment.UserName == "root") return;
        Assert.Equal(InstallKind.AllUsers, InstallFolder.KindOf(folder, Path.Combine(_root, "temp")));
    }
}

public sealed class SkippableOnWindowsFactAttribute : FactAttribute
{
    public SkippableOnWindowsFactAttribute(
        [System.Runtime.CompilerServices.CallerFilePath] string? sourceFilePath = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (OperatingSystem.IsWindows()) Skip = "Unix file modes only";
    }
}
