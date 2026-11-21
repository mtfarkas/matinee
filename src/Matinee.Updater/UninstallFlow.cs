using Matinee.Update;

namespace Matinee.Updater;

/// <summary>
/// Uninstall mode (spec "Uninstall mode"), run from the installed-apps entry, and its elevated helper step
/// <c>remove-files</c>. Only the files on the install's own file list are deleted, then the folders they leave empty,
/// so nothing Matinee didn't install is ever touched; then what earlier updates left beside the folder
/// (<see cref="FolderSwap.DeleteLeftovers"/>: an elevated update keeps the previous version as <c>.old-*</c>).
/// Exit codes as <see cref="UpdateFlow"/>.
/// </summary>
public static class UninstallFlow
{
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static int Run(UpdaterArgs a, UpdaterHost h, string dataDirectory)
    {
        if (h.Elevation.IsElevated)
        {
            h.Ui.Error(UpdateFlow.Title, SetupFlow.NotElevated);
            return UpdateFlow.Failed;
        }
        var install = UpdateFlow.FullPath(Required(a.Install));

        // The updater is on the install's own list: a copy in temp does the work, so that it can delete it.
        if (IsInside(h.SelfPath, install) && !IsInside(h.TempPath, install)) return RelaunchFromTemp(a, h);
        // Started by such a copy: wait for it to let go of the installed updater.
        if (a.Pid is int pid) h.Processes.WaitForExit(pid, UpdateFlow.ExitWait);

        while (h.Processes.RunningFrom(install, UpdateFlow.ExeName).Count > 0)
            if (!h.Ui.AskRetry(UpdateFlow.Title, "Close Matinee to uninstall it.")) return UpdateFlow.Cancelled;

        var removeData = h.Ui.AskUninstall();
        if (removeData is null) return UpdateFlow.Cancelled;

        if (Directory.Exists(install))
        {
            var list = InstallFolder.ReadList(install);
            if (list is null)
            {
                h.Ui.Error(UpdateFlow.Title, NoList(install));
                return UpdateFlow.Failed;
            }
            if (h.IsWritable(install))
            {
                if (RemoveListed(install, list) is { } problem)
                {
                    h.Ui.Error(UpdateFlow.Title, problem);
                    return UpdateFlow.Failed;
                }
                FolderSwap.DeleteLeftovers(install);
            }
            else
            {
                var code = h.Elevation.RunElevated(new UpdaterArgs(UpdaterMode.RemoveFiles, Install: install));
                if (code is null)
                {
                    h.Ui.Error(UpdateFlow.Title, "Matinee wasn't uninstalled, because admin rights weren't given.");
                    return UpdateFlow.Cancelled;
                }
                // The helper has shown its own error.
                if (code != UpdateFlow.Done) return UpdateFlow.Failed;
            }
        }

        // Only once the files are gone: a failure above leaves the entry, so uninstall can be run again.
        h.Shell.Unregister();

        if (removeData == true)
        {
            try
            {
                if (Directory.Exists(dataDirectory)) Directory.Delete(dataDirectory, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                h.Ui.Error(UpdateFlow.Title, $"Matinee is uninstalled, but some of your settings couldn't be removed "
                    + $"from {dataDirectory}.\n\n{e.Message}");
            }
        }
        return UpdateFlow.Done;
    }

    /// <summary>The elevated helper: deletes the files on the folder's list, the folders they leave empty, and the leftovers of earlier updates. Nothing else.</summary>
    public static int RunRemoveFiles(UpdaterArgs a, UpdaterHost h)
    {
        if (!h.Elevation.IsElevated)
        {
            h.Ui.Error(UpdateFlow.Title, "This step of uninstalling Matinee only runs with admin rights.");
            return UpdateFlow.Failed;
        }
        var install = UpdateFlow.FullPath(Required(a.Install));
        if (!Directory.Exists(install)) return UpdateFlow.Done;

        var list = InstallFolder.ReadList(install);
        if (list is null)
        {
            h.Ui.Error(UpdateFlow.Title, NoList(install));
            return UpdateFlow.Failed;
        }
        if (RemoveListed(install, list) is { } problem)
        {
            h.Ui.Error(UpdateFlow.Title, problem);
            return UpdateFlow.Failed;
        }
        FolderSwap.DeleteLeftovers(install);
        return UpdateFlow.Done;
    }

    private static int RelaunchFromTemp(UpdaterArgs a, UpdaterHost h)
    {
        var folder = Path.Combine(h.TempPath, $"matinee-uninstall-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, Path.GetFileName(h.SelfPath));
        File.Copy(h.SelfPath, copy);
        h.Processes.Start(copy, (a with { Pid = Environment.ProcessId }).ToArgs());
        return UpdateFlow.Done;
    }

    /// <summary>
    /// Deletes every listed file that is inside the folder (never through a linked folder), the list itself last, then
    /// the folders left empty, the install folder included. Null when everything listed is gone, else the text to show.
    /// On Windows each file is deleted through a handle whose real path was checked (<see cref="Windows.HandleDelete"/>),
    /// so a subfolder swapped for a junction after the link check can't redirect a file's delete (the empty folders are
    /// still removed by path: <c>2026-11-21-pre-public-fixes-deferred.md</c>, R3). <paramref name="afterCheck"/>
    /// is the tests' way to do that swap: it runs between the check and the delete.
    /// </summary>
    internal static string? RemoveListed(string install, FileList list, Action<string>? afterCheck = null)
    {
        var left = new List<string>();
        var folders = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        using (var deleter = Deleter.Open(install))
        {
            foreach (var relative in list.Files)
            {
                var path = Path.GetFullPath(Path.Combine(install, relative));
                if (!IsInside(path, install) || ThroughLink(install, path)) continue;
                for (var dir = Path.GetDirectoryName(path); dir is not null && IsInside(dir, install); dir = Path.GetDirectoryName(dir))
                    folders.Add(dir);
                afterCheck?.Invoke(path);
                if (deleter.Delete(path) is false) left.Add(relative);
            }
            // The list last, so a run that couldn't finish can be repeated.
            if (left.Count == 0 && deleter.Delete(Path.Combine(install, FileList.Name)) is false) left.Add(FileList.Name);
        }

        foreach (var folder in folders.OrderByDescending(f => f.Length).Append(install))
        {
            try
            {
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Something else holds it; an empty folder left behind is harmless.
            }
        }

        if (left.Count == 0) return null;
        return $"Some of Matinee's files couldn't be removed from {install}. Close anything that uses them and uninstall "
            + "again.\n\n" + string.Join("\n", left.Take(5)) + (left.Count > 5 ? "\n…" : "");
    }

    /// <summary>
    /// Deletes files of one folder: through checked handles on Windows (the elevated step runs only there), by path
    /// elsewhere. <see cref="Delete"/>: true when the file is gone, false when it couldn't be deleted, null when it
    /// turned out not to be inside the folder (skipped, like a file behind a link).
    /// </summary>
    private sealed class Deleter : IDisposable
    {
        private readonly Windows.HandleDelete? _handles;
        private readonly bool _refused;

        private Deleter(Windows.HandleDelete? handles, bool refused)
        {
            _handles = handles;
            _refused = refused;
        }

        public static Deleter Open(string install)
        {
            if (!OperatingSystem.IsWindows()) return new Deleter(null, false);
            // A folder that can't be held, or is itself a link, gets nothing deleted.
            var handles = Windows.HandleDelete.Open(install);
            return new Deleter(handles, handles is null);
        }

        public bool? Delete(string file)
        {
            if (_refused) return false;
            if (_handles is not null && OperatingSystem.IsWindows())
                return _handles.Delete(file) switch
                {
                    Windows.HandleDelete.Outcome.Deleted or Windows.HandleDelete.Outcome.Gone => true,
                    Windows.HandleDelete.Outcome.Outside => null,
                    _ => false,
                };
            try
            {
                if (!File.Exists(file)) return true;
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (OperatingSystem.IsWindows()) _handles?.Dispose();
        }
    }

    /// <summary>True if a folder between the install folder and the file is a link (junction or symlink), which could lead outside it.</summary>
    private static bool ThroughLink(string install, string file)
    {
        for (var dir = Path.GetDirectoryName(file); dir is not null && IsInside(dir, install); dir = Path.GetDirectoryName(dir))
        {
            if (Directory.Exists(dir) && new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        }
        return false;
    }

    /// <summary>True if <paramref name="path"/> is strictly inside <paramref name="folder"/>.</summary>
    private static bool IsInside(string path, string folder) =>
        UpdateFlow.FullPath(path).StartsWith(UpdateFlow.FullPath(folder) + Path.DirectorySeparatorChar, PathComparison);

    private static string NoList(string install) =>
        $"Matinee's files in {install} weren't removed, because its list of files is missing. "
        + "Delete the folder yourself if nothing else is in it.";

    private static string Required(string? value) => value ?? throw new ArgumentException("The updater needs --install.");
}
