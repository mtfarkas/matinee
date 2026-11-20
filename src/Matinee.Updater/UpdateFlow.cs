using System.Diagnostics;
using System.Text;
using Matinee.Update;

namespace Matinee.Updater;

/// <summary>
/// The update mode (spec "Update mode": wait, verify, swap, start, clean up) and the elevated helper steps it uses
/// when the install folder needs admin rights: the swap and the rollback. Exit codes: <see cref="Done"/>,
/// <see cref="Failed"/> (the previous version is in place, or the error said where it is), <see cref="Cancelled"/>.
/// </summary>
public static class UpdateFlow
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int Cancelled = 2;

    internal const string Title = "Matinee";
    internal const string ExeName = "Matinee.exe";
    internal const string StillInPlace = "The previous version is still in place.";

    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StartWatch = TimeSpan.FromSeconds(5);

    public static int RunUpdate(UpdaterArgs a, UpdaterHost h)
    {
        var install = FullPath(Required(a.Install, "--install"));
        var exe = Path.Combine(install, ExeName);

        if (!WaitForMatinee(a.Pid, install, h)) return Cancelled;

        if (!UpdateVerification.TryVerify(Required(a.Manifest, "--manifest"), Required(a.Signature, "--signature"),
                Required(a.Package, "--package"), install, h.PublicKeyPem, out var update, out var problem))
        {
            h.Ui.Error(Title, problem + " " + StillInPlace);
            return Failed;
        }
        var version = update.Manifest.Version;

        var writable = h.IsWritable(install);
        // Null when the elevated helper swapped but its result couldn't be read: the previous version's whereabouts are unknown.
        SwapResult? swap;
        if (writable)
        {
            using (var progress = h.Ui.Progress(Title, "Updating Matinee…"))
                swap = SwapHere(a.Package!, install, update, progress, out problem);
            if (swap is null)
            {
                h.Ui.Error(Title, problem!);
                return Failed;
            }
        }
        else
        {
            var code = SwapElevated(a, h, out swap);
            if (code is null)
            {
                h.Ui.Error(Title, $"Matinee {version} wasn't installed, because admin rights weren't given. {StillInPlace} "
                    + "The update is offered again the next time Matinee starts.");
                h.Processes.StartAndWatch(exe, StartWatch);
                return Cancelled;
            }
            if (code != Done)
            {
                // The helper has shown its own error.
                h.Processes.StartAndWatch(exe, StartWatch);
                return Failed;
            }
        }

        if (h.Processes.StartAndWatch(exe, StartWatch) == LaunchOutcome.Failed)
            return RollBack(install, swap, writable, version, h);

        if (writable) FolderSwap.DeleteLeftovers(install);
        DeleteQuietly(Path.Combine(h.DataDirectory, "updates"));
        try
        {
            var registered = h.Shell.FindRegistered();
            if (registered is not null && SamePath(registered.Folder, install)) h.Shell.UpdateVersion(install, version);
        }
        catch (Exception)
        {
            // Best effort: the new version is in place and running; only the installed-apps entry shows the old number.
        }
        return Done;
    }

    /// <summary>The elevated helper: verifies on its own, deletes old leftovers, extracts and swaps, and writes where the old folder went to <c>--result</c>.</summary>
    public static int RunSwap(UpdaterArgs a, UpdaterHost h)
    {
        if (!h.Elevation.IsElevated)
        {
            h.Ui.Error(Title, "This step of the update only runs with admin rights. " + StillInPlace);
            return Failed;
        }
        var install = FullPath(Required(a.Install, "--install"));
        var resultFile = Required(a.ResultFile, "--result");

        if (!UpdateVerification.TryVerify(Required(a.Manifest, "--manifest"), Required(a.Signature, "--signature"),
                Required(a.Package, "--package"), install, h.PublicKeyPem, out var update, out var problem))
        {
            h.Ui.Error(Title, problem + " " + StillInPlace);
            return Failed;
        }

        // The outer updater can't delete the old folder after an elevated swap, so the next one does.
        FolderSwap.DeleteLeftovers(install);

        SwapResult? swap;
        using (var progress = h.Ui.Progress(Title, "Updating Matinee…"))
            swap = SwapHere(a.Package!, install, update, progress, out problem);
        if (swap is null)
        {
            h.Ui.Error(Title, problem!);
            return Failed;
        }

        try
        {
            File.WriteAllText(resultFile, swap.OldFolder, new UTF8Encoding(false));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The swap is done; the outer updater only loses the ability to roll back.
        }
        return Done;
    }

    /// <summary>The elevated helper for a failed start: puts the previous version (a <c>.old-*</c> folder beside the install) back.</summary>
    public static int RunRollback(UpdaterArgs a, UpdaterHost h)
    {
        if (!h.Elevation.IsElevated)
        {
            h.Ui.Error(Title, "This step of the update only runs with admin rights.");
            return Failed;
        }
        var install = FullPath(Required(a.Install, "--install"));
        var old = Required(a.OldFolder, "--old");
        if (old.Length > 0) old = FullPath(old);

        // Elevated, so trust no argument: only ever move a Matinee folder aside, and only bring back its own old copy.
        var installKind = InstallFolder.Inspect(install);
        if ((installKind != FolderKind.Matinee && installKind != FolderKind.Missing) || (old.Length > 0 && !IsOldFolderOf(old, install)))
        {
            h.Ui.Error(Title, "The previous version of Matinee couldn't be put back.");
            return Failed;
        }

        try
        {
            FolderSwap.Rollback(install, new SwapResult(old));
        }
        catch (Exception e)
        {
            h.Ui.Error(Title, "The previous version of Matinee couldn't be put back."
                + (old.Length > 0 ? $" It is in {old}." : "") + "\n\n" + e.Message);
            return Failed;
        }
        return Done;
    }

    /// <summary>
    /// Waits for the app that handed over (<paramref name="pid"/>), then for every other Matinee running from the
    /// folder; asks Retry / Cancel while any is left. False when cancelled. Never kills anything.
    /// </summary>
    private static bool WaitForMatinee(int? pid, string install, UpdaterHost h)
    {
        while (true)
        {
            var clock = Stopwatch.StartNew();
            var exited = pid is not int own || h.Processes.WaitForExit(own, ExitWait);
            foreach (var other in h.Processes.RunningFrom(install, ExeName))
            {
                var left = ExitWait - clock.Elapsed;
                exited &= h.Processes.WaitForExit(other, left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
            if (exited && h.Processes.RunningFrom(install, ExeName).Count == 0) return true;
            if (!h.Ui.AskRetry(Title, "Close the other Matinee windows to finish updating.")) return false;
        }
    }

    /// <summary>
    /// Extracts the verified package beside the folder and swaps it in. Null with the text to show on failure: then the
    /// previous version is in place, or the text says where it is.
    /// </summary>
    internal static SwapResult? SwapHere(string package, string install, VerifiedUpdate update, IProgressWindow progress, out string? problem)
    {
        var version = update.Manifest.Version;
        string? staging = null;
        try
        {
            staging = Staging.Extract(package, install, version);
            progress.Report(0.8);
            var swap = FolderSwap.Swap(install, staging, update.Installed ?? version);
            progress.Report(1);
            problem = null;
            return swap;
        }
        catch (SwapFailedException e) when (e.OldFolder is not null)
        {
            problem = $"Matinee {version} couldn't be installed, and the previous version couldn't be put back. It is in {e.OldFolder}.";
            return null;
        }
        catch (UpdateCheckException)
        {
            problem = UpdateVerification.DidNotPass + " " + StillInPlace;
            return null;
        }
        catch (Exception e)
        {
            // Disk full, a file held open, anything: the install was never moved, or was moved back.
            if (staging is not null) DeleteQuietly(staging);
            problem = $"Matinee {version} couldn't be installed. {StillInPlace}\n\n{e.Message}";
            return null;
        }
    }

    /// <summary>Runs the elevated swap helper: its exit code (null if UAC was declined) and, on success, where the old folder went.</summary>
    private static int? SwapElevated(UpdaterArgs a, UpdaterHost h, out SwapResult? swap)
    {
        swap = null;
        var resultFile = Path.Combine(h.TempPath, $"matinee-swap-{Guid.NewGuid():N}.txt");
        try
        {
            var code = h.Elevation.RunElevated(a with { Mode = UpdaterMode.Swap, Pid = null, ResultFile = resultFile });
            if (code == Done)
            {
                try
                {
                    swap = new SwapResult(File.ReadAllText(resultFile, Encoding.UTF8));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
            return code;
        }
        finally
        {
            try
            {
                File.Delete(resultFile);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>The new version didn't start: put the previous one back (elevated if needed), start it, and say so.</summary>
    private static int RollBack(string install, SwapResult? swap, bool writable, AppVersion version, UpdaterHost h)
    {
        var restored = false;
        string? detail = null;
        if (swap is not null && writable)
        {
            try
            {
                FolderSwap.Rollback(install, swap);
                restored = true;
            }
            catch (Exception e)
            {
                detail = e.Message;
            }
        }
        else if (swap is not null)
        {
            var resultFile = Path.Combine(h.TempPath, $"matinee-rollback-{Guid.NewGuid():N}.txt");
            restored = h.Elevation.RunElevated(new UpdaterArgs(UpdaterMode.Rollback, Install: install,
                OldFolder: swap.OldFolder, ResultFile: resultFile)) == Done;
        }

        if (restored)
        {
            if (swap!.OldFolder.Length > 0) h.Processes.StartAndWatch(Path.Combine(install, ExeName), StartWatch);
            h.Ui.Error(Title, $"Matinee {version} didn't start, so the previous version was put back.");
        }
        else
        {
            var where = swap is { OldFolder.Length: > 0 } ? $" It is in {swap.OldFolder}." : "";
            h.Ui.Error(Title, $"Matinee {version} didn't start, and the previous version couldn't be put back.{where}"
                + (detail is null ? "" : "\n\n" + detail));
        }
        return Failed;
    }

    private static bool IsOldFolderOf(string old, string install) =>
        SamePath(Path.GetDirectoryName(old) ?? "", Path.GetDirectoryName(install) ?? "")
        && Path.GetFileName(old).StartsWith(Path.GetFileName(install) + ".old-", StringComparison.OrdinalIgnoreCase)
        && InstallFolder.Inspect(old) == FolderKind.Matinee;

    internal static string FullPath(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    internal static bool SamePath(string a, string b) =>
        string.Equals(FullPath(a), FullPath(b), StringComparison.OrdinalIgnoreCase);

    private static string Required(string? value, string option) =>
        value ?? throw new ArgumentException($"The updater needs {option}.");

    private static void DeleteQuietly(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
