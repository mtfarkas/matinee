namespace Matinee.Update;

/// <summary>How the running copy of Matinee got where it is, which decides how it can be updated.</summary>
public enum InstallKind
{
    /// <summary>An unzipped copy (or one run from inside the zip): updates are a download from the release page.</summary>
    Portable,

    /// <summary>Set up for this user only: the update setup runs without an admin prompt, also when Matinee closes.</summary>
    PerUser,

    /// <summary>Set up for everyone: the update setup asks for admin rights.</summary>
    AllUsers,
}

/// <summary>
/// Where Inno Setup recorded Matinee as installed: the install folder of its uninstall entry for everyone (HKLM) or
/// for this user (HKCU). Behind an interface so the kinds can be tested without the registry.
/// </summary>
public interface IInstallRecords
{
    /// <summary>
    /// The folder the uninstall entry of <paramref name="kind"/> (<see cref="InstallKind.AllUsers"/> or
    /// <see cref="InstallKind.PerUser"/>) names, or null when there is none.
    /// </summary>
    string? FolderOf(InstallKind kind);

    /// <summary>
    /// True when the setup of <paramref name="kind"/> recorded that its "Check for updates automatically" box was
    /// unticked (<see cref="InstallerIdentity.AutomaticUpdateChecksValue"/> is 0). False otherwise, portable included.
    /// </summary>
    bool UpdateChecksTurnedOff(InstallKind kind) => false;
}

/// <summary>The identity Matinee's Inno Setup script gives every version: kept equal to its <c>#define AppGuid</c> (a test checks).</summary>
public static class InstallerIdentity
{
    /// <summary>The script's <c>AppGuid</c>, without braces. Never change: it ties every version to the same install.</summary>
    public const string AppGuid = "239CFE4D-EE8A-495A-8B4B-63D604DA2E5C";

    /// <summary>Inno's uninstall key for the app, under HKLM (all users, 64-bit view) or HKCU (only me).</summary>
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{" + AppGuid + "}_is1";

    /// <summary>The value Inno writes the install folder to (no trailing separator).</summary>
    public const string AppPathValue = "Inno Setup: App Path";

    /// <summary>The standard value Inno also writes it to (with a trailing separator).</summary>
    public const string InstallLocationValue = "InstallLocation";

    /// <summary>Held by a running Matinee: the uninstaller asks for it to be closed first (the script's <c>RunningMutex</c>).</summary>
    public const string RunningMutex = "Matinee.Running";

    /// <summary>Created by the uninstaller for its whole run: no install on close while it exists (the script's <c>UninstallingMutex</c>).</summary>
    public const string UninstallingMutex = "Matinee.Uninstalling";

    /// <summary>Held by a running setup (the script's <c>SetupMutex=</c>): the uninstaller waits for it.</summary>
    public const string SetupMutex = "Matinee.Setup";

    /// <summary>Where setup records the user's choices, under HKLM (all users, 64-bit view) or HKCU (only me): the
    /// script's <c>[Registry]</c> Subkey.</summary>
    public const string ChoicesKey = @"Software\Matinee";

    /// <summary>A DWORD under <see cref="ChoicesKey"/>: 0 when setup's "Check for updates automatically" box was
    /// unticked, absent when it was ticked.</summary>
    public const string AutomaticUpdateChecksValue = "AutomaticUpdateChecks";
}

/// <summary>
/// How an install folder was set up.
/// </summary>
public static class InstallFolder
{
    /// <summary>Inno Setup's uninstaller, which setup leaves beside <c>Matinee.exe</c>: the sign of an installed copy.</summary>
    public const string Uninstaller = "unins000.exe";

    /// <summary>
    /// <see cref="InstallKind.Portable"/> under <paramref name="tempPath"/> (an installed copy zipped up and opened from
    /// the zip is still a zip) or without the <see cref="Uninstaller"/>. Otherwise the kind whose uninstall entry
    /// names this folder: all users first, then this user; portable when neither does (a copy of an install, say).
    /// </summary>
    public static InstallKind KindOf(string folder, string tempPath, IInstallRecords records)
    {
        if (IsUnderTemp(folder, tempPath) || !File.Exists(Path.Combine(folder, Uninstaller))) return InstallKind.Portable;
        if (SameFolder(records.FolderOf(InstallKind.AllUsers), folder)) return InstallKind.AllUsers;
        if (SameFolder(records.FolderOf(InstallKind.PerUser), folder)) return InstallKind.PerUser;
        return InstallKind.Portable;
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>True when both name the same folder, whatever the case (on Windows) or a trailing separator.</summary>
    public static bool SameFolder(string? recorded, string folder)
    {
        if (string.IsNullOrWhiteSpace(recorded)) return false;
        try
        {
            return Normalise(recorded).Equals(Normalise(folder), PathComparison);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false; // a recorded value that isn't a path names no folder
        }
    }

    private static string Normalise(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim().Trim('"')));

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
