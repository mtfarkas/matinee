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
    }

    [Fact]
    public void IsEmptyOrMissingSeesFilesAndFolders()
    {
        Assert.True(InstallFolder.IsEmptyOrMissing(Path.Combine(_root, "nope")));
        var folder = Path.Combine(_root, "e");
        Directory.CreateDirectory(folder);
        Assert.True(InstallFolder.IsEmptyOrMissing(folder));
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        Assert.False(InstallFolder.IsEmptyOrMissing(folder));
    }

    private static string MakeInstalled(string parent)
    {
        var folder = Path.Combine(parent, "Matinee");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Matinee.exe"), "x");
        File.WriteAllText(Path.Combine(folder, InstallFolder.Uninstaller), "u");
        return folder;
    }

    /// <summary>Inno's uninstall entries as a test sets them: the folder each kind's entry names, or none.</summary>
    private sealed class Records(string? allUsers = null, string? perUser = null) : IInstallRecords
    {
        public string? FolderOf(InstallKind kind) => kind switch
        {
            InstallKind.AllUsers => allUsers,
            InstallKind.PerUser => perUser,
            _ => null,
        };
    }

    private string Temp => Path.Combine(_root, "temp");

    [Fact]
    public void AFolderWithoutTheUninstallerIsPortable()
    {
        var folder = MakeInstall();
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, Temp, new Records(perUser: folder)));
    }

    [Fact]
    public void AFolderUnderTempIsPortable()
    {
        // An installed copy zipped up and opened from the zip still has the uninstaller beside it.
        var folder = MakeInstalled(Path.Combine(Temp, "unzipped"));
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, Temp, new Records(perUser: folder)));
    }

    [Fact]
    public void AFolderThisUsersEntryNamesIsPerUser()
    {
        // An only-me install outside %LOCALAPPDATA% (D:\Matinee, say) whatever this user may write there.
        var folder = MakeInstalled(Path.Combine(_root, "Programs"));
        Assert.Equal(InstallKind.PerUser, InstallFolder.KindOf(folder, Temp, new Records(perUser: folder)));
    }

    [Fact]
    public void AFolderTheMachinesEntryNamesIsAllUsers()
    {
        // An all-users install in a folder this user can write to (one that inherits Modify, or with UAC off).
        var folder = MakeInstalled(Path.Combine(_root, "Programs"));
        Assert.Equal(InstallKind.AllUsers, InstallFolder.KindOf(folder, Temp, new Records(allUsers: folder)));
    }

    [Fact]
    public void TheEntryMatchesWhateverItsCaseOrTrailingSeparator()
    {
        var folder = MakeInstalled(Path.Combine(_root, "Programs"));
        // Inno's InstallLocation ends in a separator.
        var recorded = (OperatingSystem.IsWindows() ? folder.ToUpperInvariant() : folder) + Path.DirectorySeparatorChar;
        Assert.Equal(InstallKind.AllUsers, InstallFolder.KindOf(folder, Temp, new Records(allUsers: recorded)));
    }

    [Fact]
    public void AnInstalledFolderNoEntryNamesIsPortable()
    {
        // A copy of an install somewhere else: the entries name the real one.
        var folder = MakeInstalled(Path.Combine(_root, "Copy"));
        var real = Path.Combine(_root, "Programs", "Matinee");
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, Temp, new Records(real, real)));
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, Temp, new Records()));
        Assert.Equal(InstallKind.Portable, InstallFolder.KindOf(folder, Temp, new Records("\0bad|<>", " ")));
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
