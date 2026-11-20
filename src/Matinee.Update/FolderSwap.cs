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

    public static SwapResult Swap(string installFolder, string stagingFolder, AppVersion oldVersion, Action<TimeSpan>? sleep = null)
    {
        sleep ??= Thread.Sleep;
        var install = Normalize(installFolder);

        if (InstallFolder.IsEmptyOrMissing(install))
        {
            if (Directory.Exists(install)) Directory.Delete(install);
            MoveWithRetry(stagingFolder, install, sleep);
            return new SwapResult("");
        }

        var oldFolder = FreeName(install + ".old-" + oldVersion);
        MoveWithRetry(install, oldFolder, sleep);
        try
        {
            MoveWithRetry(stagingFolder, install, sleep);
        }
        catch
        {
            // The new folder never landed: put the old one back before reporting the failure.
            MoveWithRetry(oldFolder, install, sleep);
            throw;
        }
        return new SwapResult(oldFolder);
    }

    /// <summary>Moves the failed new folder aside (to <c>&lt;name&gt;.failed</c>) and puts the old one back.</summary>
    public static void Rollback(string installFolder, SwapResult swap, Action<TimeSpan>? sleep = null)
    {
        sleep ??= Thread.Sleep;
        var install = Normalize(installFolder);

        if (Directory.Exists(install))
            MoveWithRetry(install, FreeName(install + ".failed"), sleep);
        if (swap.OldFolder.Length > 0 && Directory.Exists(swap.OldFolder))
            MoveWithRetry(swap.OldFolder, install, sleep);
    }

    /// <summary>Deletes the <c>.old-*</c>, <c>.new-*</c> and <c>.failed*</c> folders beside the install folder. Best effort.</summary>
    public static void DeleteLeftovers(string installFolder)
    {
        try
        {
            var install = Normalize(installFolder);
            var parent = Path.GetDirectoryName(install);
            if (parent is null) return;
            var name = Path.GetFileName(install);
            string[] prefixes = [name + ".old-", name + ".new-", name + ".failed"];

            foreach (var dir in Directory.EnumerateDirectories(parent))
            {
                var sibling = Path.GetFileName(dir);
                if (!prefixes.Any(p => sibling.StartsWith(p, PathComparison))) continue;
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

    private static string Normalize(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    /// <summary>The path itself if free, otherwise <c>path-2</c>, <c>path-3</c>, …</summary>
    private static string FreeName(string path)
    {
        var candidate = path;
        for (var n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++) candidate = $"{path}-{n}";
        return candidate;
    }

    private static void MoveWithRetry(string from, string to, Action<TimeSpan> sleep)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Typically a file in the folder still open (antivirus, Explorer). Try again shortly.
                if (attempt >= Attempts) throw;
                sleep(RetryDelay);
            }
        }
    }
}
