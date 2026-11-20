using Matinee.Update;

namespace Matinee.Updater;

/// <summary>
/// Setup mode (spec "Setup mode"): the setup exe is the updater with a signed release built in. It checks the release,
/// asks where to install (or offers the update of the registered install), puts the files in place through the same
/// stage-and-swap path as <see cref="UpdateFlow"/> (the elevated <c>swap</c> step when the folder needs admin rights),
/// registers the install and offers to open it. Exit codes as <see cref="UpdateFlow"/>.
/// </summary>
public static class SetupFlow
{
    internal const string NotElevated = "Run setup normally. It asks for admin rights itself if the folder needs them.";
    internal const string PickEmpty = "Pick an empty folder.";
    private const string OpenLabel = "Open Matinee";

    public static int Run(UpdaterHost h, string defaultFolder)
    {
        // Elevated, the shortcuts, the entry and the default folder would land in the admin's profile, and Open would
        // start Matinee elevated. Refusing here is what keeps "Open Matinee" unelevated.
        if (h.Elevation.IsElevated)
        {
            h.Ui.Error(UpdateFlow.Title, NotElevated);
            return UpdateFlow.Failed;
        }

        var payload = SetupBundle.TryRead(h.SelfPath);
        if (payload is null)
        {
            h.Ui.Error(UpdateFlow.Title, "Run Matinee to update it.");
            return UpdateFlow.Failed;
        }

        var work = Path.Combine(h.TempPath, $"matinee-setup-{Guid.NewGuid():N}");
        try
        {
            return Install(payload, work, h, defaultFolder);
        }
        finally
        {
            UpdateFlow.DeleteQuietly(work);
        }
    }

    /// <summary>The bundled release written out as files, where the swap (in-process or elevated) reads it.</summary>
    private sealed record Unpacked(string Package, string Manifest, string Signature);

    private static int Install(SetupPayload payload, string work, UpdaterHost h, string defaultFolder)
    {
        Unpacked files;
        VerifiedUpdate? release;
        string? problem;
        using (h.Ui.Progress(UpdateFlow.Title, "Getting Matinee ready…"))
        {
            try
            {
                files = Unpack(payload, h.SelfPath, work);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                h.Ui.Error(UpdateFlow.Title, "Matinee couldn't be installed.\n\n" + e.Message);
                return UpdateFlow.Failed;
            }
            // Before anything else is shown: a setup exe that doesn't pass its check offers nothing.
            UpdateVerification.TryVerifyRelease(payload.Manifest, payload.Signature, files.Package, h.PublicKeyPem,
                out release, out problem);
        }
        if (release is null)
        {
            h.Ui.Error(UpdateFlow.Title, problem!);
            return UpdateFlow.Failed;
        }
        var version = release.Manifest.Version;

        var registered = h.Shell.FindRegistered();
        var existingFolder = registered is not null && Directory.Exists(registered.Folder)
            ? UpdateFlow.FullPath(registered.Folder)
            : null;
        var existing = existingFolder is null ? null : InstallFolder.ReadList(existingFolder)?.Version ?? registered!.Version;
        if (existing is { } installed && installed >= version)
            return Finish(existingFolder!, $"Matinee {installed} is already installed.", h);

        var prompt = new InstallPrompt(version, existingFolder ?? UpdateFlow.FullPath(defaultFolder), existing,
            folder => NeedsAdmin(folder, h), ValidateFolder);
        var choice = h.Ui.AskInstall(prompt);
        if (choice is null) return UpdateFlow.Cancelled;
        if (ValidateFolder(choice.Folder) is { } refused)
        {
            h.Ui.Error(UpdateFlow.Title, refused);
            return UpdateFlow.Failed;
        }
        var target = UpdateFlow.FullPath(choice.Folder);

        // A Matinee folder with no entry is adopted: updated if older, registered as it is otherwise.
        var list = InstallFolder.Inspect(target) == FolderKind.Matinee ? InstallFolder.ReadList(target) : null;
        if (list is null || list.Version < version)
        {
            if (!InstallFolder.IsEmptyOrMissing(target) && !UpdateFlow.WaitForMatinee(null, target, h))
                return UpdateFlow.Cancelled;
            var code = PutInPlace(files, release, target, h);
            if (code != UpdateFlow.Done) return code;
        }
        var now = list is not null && list.Version >= version ? list.Version : version;

        try
        {
            h.Shell.Register(target, now, FolderSize(target), choice.DesktopShortcut);
        }
        catch (Exception e)
        {
            h.Ui.Error(UpdateFlow.Title, $"Matinee is installed in {target}, but it couldn't be added to the Start menu "
                + "and the installed apps.\n\n" + e.Message);
            return UpdateFlow.Failed;
        }
        return Finish(target, "Matinee is installed.", h);
    }

    private static Unpacked Unpack(SetupPayload payload, string self, string work)
    {
        Directory.CreateDirectory(work);
        var files = new Unpacked(Path.Combine(work, "package.zip"), Path.Combine(work, "release.json"),
            Path.Combine(work, "release.json.sig"));
        payload.ExtractZip(self, files.Package);
        File.WriteAllBytes(files.Manifest, payload.Manifest);
        File.WriteAllBytes(files.Signature, payload.Signature);
        return files;
    }

    /// <summary>Extracts and swaps in-process when the folder is writable, otherwise through the elevated <c>swap</c> step.</summary>
    private static int PutInPlace(Unpacked files, VerifiedUpdate release, string target, UpdaterHost h)
    {
        var version = release.Manifest.Version;
        if (h.IsWritable(target))
        {
            SwapResult? swap = null;
            string? problem;
            using (var progress = h.Ui.Progress(UpdateFlow.Title, "Installing Matinee…"))
            {
                if (UpdateVerification.TryCheckFolder(release, target, out var update, out problem))
                    swap = UpdateFlow.SwapHere(files.Package, target, update, progress, out problem);
            }
            if (swap is null)
            {
                h.Ui.Error(UpdateFlow.Title, problem!);
                return UpdateFlow.Failed;
            }
            FolderSwap.DeleteLeftovers(target);
            return UpdateFlow.Done;
        }

        var code = UpdateFlow.SwapElevated(new UpdaterArgs(UpdaterMode.Swap, Install: target, Package: files.Package,
            Manifest: files.Manifest, Signature: files.Signature), h, out _);
        if (code is null)
        {
            h.Ui.Error(UpdateFlow.Title, $"Matinee {version} wasn't installed, because admin rights weren't given.");
            return UpdateFlow.Cancelled;
        }
        // Otherwise the helper has shown its own error.
        return code == UpdateFlow.Done ? UpdateFlow.Done : UpdateFlow.Failed;
    }

    /// <summary>The last page: the text with Open Matinee / Close. Open starts Matinee normally; setup itself is never elevated.</summary>
    private static int Finish(string folder, string text, UpdaterHost h)
    {
        if (h.Ui.Done(UpdateFlow.Title, text, OpenLabel))
            h.Processes.StartAndWatch(Path.Combine(folder, UpdateFlow.ExeName), UpdateFlow.StartWatch);
        return UpdateFlow.Done;
    }

    /// <summary>Null if setup can install into the folder: it's empty or missing, or a clean Matinee install.</summary>
    internal static string? ValidateFolder(string folder)
    {
        try
        {
            if (!Path.IsPathFullyQualified(folder)) return PickEmpty;
            var full = UpdateFlow.FullPath(folder);
            if (File.Exists(full)) return PickEmpty;
            return InstallFolder.IsEmptyOrMissing(full) || InstallFolder.Inspect(full) == FolderKind.Matinee ? null : PickEmpty;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return PickEmpty;
        }
    }

    /// <summary>Whether installing into the folder needs admin rights. A folder that doesn't exist yet is judged by the folder it would be created in.</summary>
    private static bool NeedsAdmin(string folder, UpdaterHost h)
    {
        try
        {
            return !h.IsWritable(UpdateFlow.FullPath(folder));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
        {
            return false;
        }
    }

    /// <summary>The installed size for the installed-apps entry; 0 if it can't be read.</summary>
    private static long FolderSize(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
