namespace Matinee.Update;

public enum FolderKind
{
    /// <summary><c>Matinee.exe</c>, a readable file list, and nothing in the folder that the list doesn't name.</summary>
    Matinee,

    /// <summary>A Matinee install with files of someone else's in it.</summary>
    Mixed,

    /// <summary>No readable file list (0.6.0 and earlier) or no <c>Matinee.exe</c>.</summary>
    NotMatinee,

    /// <summary>The folder doesn't exist.</summary>
    Missing,
}

/// <summary>How the running copy of Matinee got where it is, which decides how it can be updated.</summary>
public enum InstallKind
{
    /// <summary>An unzipped copy (or one run from inside the zip): updates are a download from the release page.</summary>
    Portable,

    /// <summary>Set up for this user only: the update setup runs without an admin prompt, also when Matinee closes.</summary>
    PerUser,

    /// <summary>Set up for everyone (the folder isn't writable by this user): the update setup asks for admin rights.</summary>
    AllUsers,
}

/// <summary>
/// What counts as a Matinee install folder. The swap renames and deletes whole folders, so a folder is only
/// <see cref="FolderKind.Matinee"/> when every file in it is accounted for.
/// </summary>
public static class InstallFolder
{
    /// <summary>Inno Setup's uninstaller, which setup leaves beside <c>Matinee.exe</c>: the sign of an installed copy.</summary>
    public const string Uninstaller = "unins000.exe";

    /// <summary>
    /// <see cref="InstallKind.Portable"/> under <paramref name="tempPath"/> (an installed copy zipped up and opened from
    /// the zip is still a zip) or without the <see cref="Uninstaller"/>; otherwise per-user when this user can write
    /// the folder, all-users when not.
    /// </summary>
    public static InstallKind KindOf(string folder, string tempPath)
    {
        if (IsUnderTemp(folder, tempPath) || !File.Exists(Path.Combine(folder, Uninstaller))) return InstallKind.Portable;
        return IsWritable(folder) ? InstallKind.PerUser : InstallKind.AllUsers;
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static FolderKind Inspect(string folder)
    {
        if (!Directory.Exists(folder)) return FolderKind.Missing;
        if (!File.Exists(Path.Combine(folder, "Matinee.exe"))) return FolderKind.NotMatinee;
        var list = ReadList(folder);
        if (list is null) return FolderKind.NotMatinee;

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var listed = new HashSet<string>(list.Files, comparer) { FileList.Name };
        var root = Path.GetFullPath(folder);
        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
                if (!listed.Contains(relative)) return FolderKind.Mixed;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            // Can't see everything in it, so don't treat it as ours.
            return FolderKind.NotMatinee;
        }

        return FolderKind.Matinee;
    }

    /// <summary>The folder's file list, or null if there is none or it can't be read.</summary>
    public static FileList? ReadList(string folder)
    {
        try
        {
            return FileList.Read(Path.Combine(folder, FileList.Name));
        }
        catch (UpdateCheckException)
        {
            return null;
        }
    }

    /// <summary>
    /// True if a file can be created and deleted both in the folder and in its parent (the swap renames the
    /// folder, which needs the parent). A folder or parent that doesn't exist yet is probed at its nearest existing
    /// ancestor, where it would be created: a fresh install into a missing folder needs no admin rights when that is
    /// writable.
    /// </summary>
    public static bool IsWritable(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var parent = Path.GetDirectoryName(full);
        return CanWriteIn(NearestExisting(full)) && (parent is null || CanWriteIn(NearestExisting(parent)));
    }

    /// <summary>The directory itself if it exists, otherwise its closest ancestor that does (the root at worst).</summary>
    private static string NearestExisting(string directory)
    {
        var current = directory;
        while (!Directory.Exists(current) && Path.GetDirectoryName(current) is { } up) current = up;
        return current;
    }

    private static bool CanWriteIn(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".matinee-probe-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>True if <paramref name="folder"/> is <paramref name="tempPath"/> or inside it.</summary>
    public static bool IsUnderTemp(string folder, string tempPath)
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(tempPath));
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (full.Equals(temp, PathComparison)) return true;
        return full.StartsWith(temp + Path.DirectorySeparatorChar, PathComparison);
    }

    public static bool IsEmptyOrMissing(string folder) =>
        !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any();
}
