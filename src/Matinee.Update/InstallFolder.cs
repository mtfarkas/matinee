namespace Matinee.Update;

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
/// How an install folder was set up and whether this user can write to it.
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

    /// <summary>True if the folder doesn't exist or has nothing in it.</summary>
    public static bool IsEmptyOrMissing(string folder) =>
        !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any();
}
