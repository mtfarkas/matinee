using Matinee.Update;

namespace Matinee.Update.Tests;

public sealed class FolderSwapTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-fs-" + Guid.NewGuid().ToString("N"));

    public FolderSwapTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string Folder(string name, string marker)
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "marker.txt"), marker);
        return folder;
    }

    private static string Marker(string folder) => File.ReadAllText(Path.Combine(folder, "marker.txt"));

    private static readonly AppVersion Old = new(0, 6, 1);

    [Fact]
    public void SwapKeepsTheFolderName()
    {
        var install = Folder("Zoë's Matinee", "old");
        var staging = Folder("Zoë's Matinee.new-0.7.0", "new");

        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        Assert.Equal("new", Marker(install));
        Assert.Equal(Path.Combine(_root, "Zoë's Matinee.old-0.6.1"), result.OldFolder);
        Assert.Equal("old", Marker(result.OldFolder));
        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void SwapStepsAroundAnExistingOldFolder()
    {
        var install = Folder("Matinee", "old");
        var staging = Folder("Matinee.new-0.7.0", "new");
        Folder("Matinee.old-0.6.1", "crashed earlier");

        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        Assert.Equal(Path.Combine(_root, "Matinee.old-0.6.1-2"), result.OldFolder);
        Assert.Equal("old", Marker(result.OldFolder));
        Assert.Equal("crashed earlier", Marker(Path.Combine(_root, "Matinee.old-0.6.1")));
        Assert.Equal("new", Marker(install));
    }

    private static Action<string, string> FailOnMoveInto(string target, Func<Exception> error) =>
        (from, to) =>
        {
            if (string.Equals(to, target, StringComparison.OrdinalIgnoreCase)) throw error();
            Directory.Move(from, to);
        };

    [Fact]
    public void SwapRestoresTheOldFolderWhenTheSecondRenameFails()
    {
        var install = Folder("Matinee", "old");
        var staging = Folder("Matinee.new-0.7.0", "new");
        var moves = 0;

        // Fails the staging -> install move only; the restore (old -> install) goes through.
        var e = Assert.Throws<SwapFailedException>(() =>
            FolderSwap.Swap(install, staging, Old, _ => { }, (from, to) =>
            {
                if (from == staging) throw new IOException("boom");
                moves++;
                Directory.Move(from, to);
            }));

        Assert.Null(e.OldFolder);
        Assert.Equal(2, moves);
        Assert.Equal("old", Marker(install));
        Assert.False(Directory.Exists(Path.Combine(_root, "Matinee.old-0.6.1")));
        Assert.Equal("new", Marker(staging));
    }

    [Fact]
    public void SwapSaysWhereTheOldFolderIsWhenTheRestoreFailsToo()
    {
        var install = Folder("Matinee", "old");
        var staging = Folder("Matinee.new-0.7.0", "new");
        var oldFolder = Path.Combine(_root, "Matinee.old-0.6.1");

        // Every move into the install fails: the new one, and the restore.
        var e = Assert.Throws<SwapFailedException>(() =>
            FolderSwap.Swap(install, staging, Old, _ => { }, FailOnMoveInto(install, () => new IOException("boom"))));

        Assert.Equal(oldFolder, e.OldFolder);
        Assert.Equal("old", Marker(oldFolder));
        Assert.False(Directory.Exists(install));
        Assert.IsType<AggregateException>(e.InnerException);
    }

    [Fact]
    public void AMissingStagingFolderLeavesTheInstallUntouched()
    {
        var install = Folder("Matinee", "old");
        var sleeps = 0;

        Assert.Throws<DirectoryNotFoundException>(() =>
            FolderSwap.Swap(install, Path.Combine(_root, "Matinee.new-0.7.0"), Old, _ => sleeps++));

        Assert.Equal("old", Marker(install));
        Assert.Empty(Directory.GetDirectories(_root, "Matinee.old-*"));
        Assert.Equal(0, sleeps);
    }

    [Fact]
    public void TransientErrorsAreRetriedButMissingFoldersAreNot()
    {
        var install = Folder("Matinee", "old");
        var staging = Folder("Matinee.new-0.7.0", "new");
        var failures = 3;
        var sleeps = 0;
        FolderSwap.Swap(install, staging, Old, _ => sleeps++, (from, to) =>
        {
            if (failures-- > 0) throw new UnauthorizedAccessException();
            Directory.Move(from, to);
        });
        Assert.Equal("new", Marker(install));
        Assert.Equal(3, sleeps);

        var other = Folder("Other", "old");
        var otherStaging = Folder("Other.new-0.7.0", "new");
        sleeps = 0;
        Assert.Throws<SwapFailedException>(() =>
            FolderSwap.Swap(other, otherStaging, Old, _ => sleeps++,
                (from, to) =>
                {
                    if (from == otherStaging) throw new DirectoryNotFoundException();
                    Directory.Move(from, to);
                }));
        Assert.Equal(0, sleeps);
        Assert.Equal("old", Marker(other));
    }

    [Fact]
    public void RollbackWithAMissingOldFolderLeavesTheNewOneInPlace()
    {
        var install = Folder("Matinee", "new");

        Assert.Throws<DirectoryNotFoundException>(() =>
            FolderSwap.Rollback(install, new SwapResult(Path.Combine(_root, "Matinee.old-0.6.1")), _ => { }));

        Assert.Equal("new", Marker(install));
        Assert.Empty(Directory.GetDirectories(_root, "Matinee.failed*"));
    }

    [Fact]
    public void RollbackPutsTheOldVersionBack()
    {
        var install = Folder("Matinee", "old");
        var staging = Folder("Matinee.new-0.7.0", "new");
        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        FolderSwap.Rollback(install, result);

        Assert.Equal("old", Marker(install));
        Assert.False(Directory.Exists(result.OldFolder));
        Assert.Equal("new", Marker(Path.Combine(_root, "Matinee.failed")));
    }

    [Fact]
    public void RollbackStepsAroundAnExistingFailedFolder()
    {
        var install = Folder("Matinee", "old");
        var staging = Folder("Matinee.new-0.7.0", "new");
        Folder("Matinee.failed", "earlier");
        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        FolderSwap.Rollback(install, result);

        Assert.Equal("old", Marker(install));
        Assert.Equal("earlier", Marker(Path.Combine(_root, "Matinee.failed")));
        Assert.Equal("new", Marker(Path.Combine(_root, "Matinee.failed-2")));
    }

    [Fact]
    public void FreshInstallMovesStagingIntoPlace()
    {
        var install = Path.Combine(_root, "Matinee");
        var staging = Folder("Matinee.new-0.7.0", "new");

        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        Assert.Equal("", result.OldFolder);
        Assert.Equal("new", Marker(install));
        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void AnEmptyInstallFolderIsReplacedWithoutAnOldCopy()
    {
        var install = Path.Combine(_root, "Matinee");
        Directory.CreateDirectory(install);
        var staging = Folder("Matinee.new-0.7.0", "new");

        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        Assert.Equal("", result.OldFolder);
        Assert.Equal("new", Marker(install));
        Assert.Empty(Directory.GetDirectories(_root, "Matinee.old-*"));
    }

    [Fact]
    public void RollbackOfAFreshInstallRemovesTheNewFolder()
    {
        var install = Path.Combine(_root, "Matinee");
        var staging = Folder("Matinee.new-0.7.0", "new");
        var result = FolderSwap.Swap(install, staging, Old, _ => { });

        FolderSwap.Rollback(install, result);

        Assert.False(Directory.Exists(install));
        Assert.Equal("new", Marker(Path.Combine(_root, "Matinee.failed")));
    }

    [Fact]
    public void DeleteLeftoversRemovesOldAndNewSiblingsOnly()
    {
        var install = Folder("Matinee", "keep");
        Ours("Matinee.old-0.6.1");
        Ours("Matinee.old-0.6.1-2");
        Ours("Matinee.new-0.7.0");
        Ours("Matinee.failed");
        Ours("Matinee.failed-2");
        Ours("Matinee2.old-1.0.0");
        Ours("Other.old-0.6.1");
        Ours("Matinee.backup");
        File.WriteAllText(Path.Combine(_root, "Matinee.old-notes.txt"), "a file, not ours");

        FolderSwap.DeleteLeftovers(install);

        Assert.Equal("keep", Marker(install));
        var remaining = Directory.GetFileSystemEntries(_root).Select(p => Path.GetFileName(p)).Order().ToArray();
        Assert.Equal(
            new[] { "Matinee", "Matinee.backup", "Matinee.old-notes.txt", "Matinee2.old-1.0.0", "Other.old-0.6.1" }.Order().ToArray(),
            remaining);
    }

    [Fact]
    public void DeleteLeftoversNeverTouchesFoldersThatOnlyShareTheName()
    {
        // Installing into D:\Backup must not delete D:\Backup.old-laptop.
        var install = Folder("Backup", "keep");
        Folder("Backup.old-laptop", "mine");
        Folder("Backup.new-photos", "mine");
        Folder("Backup.failed-drive", "mine");
        var mixed = Ours("Backup.old-0.6.1");
        File.WriteAllText(Path.Combine(mixed, "notes.txt"), "mine");

        FolderSwap.DeleteLeftovers(install);

        Assert.Equal("mine", Marker(Path.Combine(_root, "Backup.old-laptop")));
        Assert.Equal("mine", Marker(Path.Combine(_root, "Backup.new-photos")));
        Assert.Equal("mine", Marker(Path.Combine(_root, "Backup.failed-drive")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(mixed, "notes.txt")));
    }

    /// <summary>A clean Matinee folder: what an earlier swap leaves beside the install.</summary>
    private string Ours(string name)
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Matinee.exe"), "x");
        FileList.Build(folder, Old).Write(Path.Combine(folder, FileList.Name));
        return folder;
    }
}
