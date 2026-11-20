namespace Matinee.Update;

/// <summary>What <see cref="FolderSwap.Swap"/> did: where the previous install went ("" for a fresh install).</summary>
public sealed record SwapResult(string OldFolder);

/// <summary>
/// Replaces the install folder with a staged one by renaming, so the swap either lands whole or the previous version
/// stays (or is put back) in place. Folder names are kept as they are, whatever they are called.
/// </summary>
public static class FolderSwap
{
    private const int Attempts = 10;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static SwapResult Swap(string installFolder, string stagingFolder, AppVersion oldVersion, Action<TimeSpan>? sleep = null) =>
        Swap(installFolder, stagingFolder, oldVersion, sleep, Directory.Move);

    internal static SwapResult Swap(string installFolder, string stagingFolder, AppVersion oldVersion,
        Action<TimeSpan>? sleep, Action<string, string> move)
    {
        sleep ??= Thread.Sleep;
        var install = Normalize(installFolder);

        // Nothing is touched until the new folder is known to be there.
        if (!Directory.Exists(stagingFolder))
            throw new DirectoryNotFoundException($"The staged update folder is missing: {stagingFolder}");

        if (InstallFolder.IsEmptyOrMissing(install))
        {
            if (Directory.Exists(install)) Directory.Delete(install);
            MoveWithRetry(stagingFolder, install, sleep, move);
            return new SwapResult("");
        }

        var oldFolder = FreeName(install + ".old-" + oldVersion);
        MoveWithRetry(install, oldFolder, sleep, move);
        try
        {
            MoveWithRetry(stagingFolder, install, sleep, move);
        }
        catch (Exception original)
        {
            // The new folder never landed: put the old one back before reporting the failure.
            try
            {
                MoveWithRetry(oldFolder, install, sleep, move);
            }
            catch (Exception restore)
            {
                throw new SwapFailedException(
                    $"The update failed and the previous version could not be put back; it is in {oldFolder}.",
                    oldFolder, new AggregateException(original, restore));
            }
            throw new SwapFailedException("The update could not be put in place; the previous version was kept.", null, original);
        }
        return new SwapResult(oldFolder);
    }

    /// <summary>Moves the failed new folder aside (to <c>&lt;name&gt;.failed</c>) and puts the old one back.</summary>
    public static void Rollback(string installFolder, SwapResult swap, Action<TimeSpan>? sleep = null) =>
        Rollback(installFolder, swap, sleep, Directory.Move);

    internal static void Rollback(string installFolder, SwapResult swap, Action<TimeSpan>? sleep, Action<string, string> move)
    {
        sleep ??= Thread.Sleep;
        var install = Normalize(installFolder);

        // Never move the new folder away unless the old one is there to take its place.
        if (swap.OldFolder.Length > 0 && !Directory.Exists(swap.OldFolder))
            throw new DirectoryNotFoundException($"The previous version is missing: {swap.OldFolder}");

        if (Directory.Exists(install))
            MoveWithRetry(install, FreeName(install + ".failed"), sleep, move);
        if (swap.OldFolder.Length > 0)
            MoveWithRetry(swap.OldFolder, install, sleep, move);
    }

    /// <summary>
    /// Deletes the leftovers of earlier swaps beside the install folder: <c>.old-*</c> folders that are clean Matinee
    /// installs, and <c>.new-*</c> and <c>.failed*</c> folders that hold a Matinee file list. A folder that only shares
    /// the name (<c>Backup.old-laptop</c> beside <c>Backup</c>) is never touched. Best effort.
    /// </summary>
    public static void DeleteLeftovers(string installFolder)
    {
        try
        {
            var install = Normalize(installFolder);
            var parent = Path.GetDirectoryName(install);
            if (parent is null) return;
            var name = Path.GetFileName(install);

            foreach (var dir in Directory.EnumerateDirectories(parent))
            {
                if (!IsLeftover(dir, name)) continue;
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool IsLeftover(string dir, string name)
    {
        var sibling = Path.GetFileName(dir);
        if (new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        if (sibling.StartsWith(name + ".old-", PathComparison)) return InstallFolder.Inspect(dir) == FolderKind.Matinee;
        if (sibling.StartsWith(name + ".new-", PathComparison) || sibling.StartsWith(name + ".failed", PathComparison))
            return File.Exists(Path.Combine(dir, FileList.Name));
        return false;
    }

    private static string Normalize(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    /// <summary>The path itself if free, otherwise <c>path-2</c>, <c>path-3</c>, …</summary>
    private static string FreeName(string path)
    {
        var candidate = path;
        for (var n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++) candidate = $"{path}-{n}";
        return candidate;
    }

    private static void MoveWithRetry(string from, string to, Action<TimeSpan> sleep, Action<string, string> move)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                move(from, to);
                return;
            }
            catch (Exception e) when (IsTransient(e))
            {
                // A file in the folder still open (antivirus, Explorer). Try again shortly.
                if (attempt >= Attempts) throw;
                sleep(RetryDelay);
            }
        }
    }

    /// <summary>Errors that can clear up on their own: access denied, or a sharing/lock violation on Windows.</summary>
    private static bool IsTransient(Exception e) => e switch
    {
        UnauthorizedAccessException => true,
        DirectoryNotFoundException or FileNotFoundException => false,
        IOException io when OperatingSystem.IsWindows() => (io.HResult & 0xFFFF) is 32 or 33,
        _ => false,
    };
}

/// <summary>
/// The swap didn't land. <see cref="OldFolder"/> is null when the previous version is back under the install name,
/// otherwise the path where it now sits.
/// </summary>
public sealed class SwapFailedException(string message, string? oldFolder, Exception inner) : IOException(message, inner)
{
    public string? OldFolder { get; } = oldFolder;
}
