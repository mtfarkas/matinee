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

    [Fact]
    public void SwapRestoresTheOldFolderWhenTheSecondRenameFails()
    {
        var install = Folder("Matinee", "old");
        var staging = Path.Combine(_root, "Matinee.new-0.7.0"); // never created

        var sleeps = 0;
        Assert.ThrowsAny<IOException>(() => FolderSwap.Swap(install, staging, Old, _ => sleeps++));

        Assert.Equal("old", Marker(install));
        Assert.False(Directory.Exists(Path.Combine(_root, "Matinee.old-0.6.1")));
        Assert.True(sleeps > 0);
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
        Folder("Matinee.old-0.6.1", "x");
        Folder("Matinee.old-0.6.1-2", "x");
        Folder("Matinee.new-0.7.0", "x");
        Folder("Matinee.failed", "x");
        Folder("Matinee.failed-2", "x");
        Folder("Matinee2.old-1.0.0", "other");
        Folder("Other.old-0.6.1", "other");
        Folder("Matinee.backup", "other");
        File.WriteAllText(Path.Combine(_root, "Matinee.old-notes.txt"), "a file, not ours");

        FolderSwap.DeleteLeftovers(install);

        Assert.Equal("keep", Marker(install));
        var remaining = Directory.GetFileSystemEntries(_root).Select(p => Path.GetFileName(p)).Order().ToArray();
        Assert.Equal(
            new[] { "Matinee", "Matinee.backup", "Matinee.old-notes.txt", "Matinee2.old-1.0.0", "Other.old-0.6.1" }.Order().ToArray(),
            remaining);
    }
}
