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
        // Holds the package open from its check to its extraction (the work folder is deleted after this returns).
        using var verified = release;
        var version = release.Manifest.Version;

        // The installed-apps entry, when its folder is still there with a known version: setup's update page.
        var registered = h.Shell.FindRegistered();
        string? existingFolder = null;
        AppVersion? existing = null;
        if (registered is not null && Directory.Exists(registered.Folder))
        {
            existing = InstallFolder.ReadList(registered.Folder)?.Version ?? registered.Version;
            if (existing is not null) existingFolder = UpdateFlow.FullPath(registered.Folder);
        }
        if (existing is { } installed && installed >= version)
            return OfferOpen(existingFolder!, $"Matinee {installed} is already installed.", h);

        var prompt = new InstallPrompt(version, existingFolder ?? UpdateFlow.FullPath(defaultFolder), existing,
            folder => NeedsAdmin(folder, h), ValidateFolder);
        var choice = h.Ui.AskInstall(prompt);
        if (choice is null) return UpdateFlow.Cancelled;
        if (ValidateFolder(choice.Folder) is { } refused)
        {
            // The update page's own folder: say why it can't be updated, not to pick another one.
            if (existingFolder is not null && UpdateFlow.SamePath(choice.Folder, existingFolder)
                && InstallFolder.Inspect(existingFolder) == FolderKind.Mixed)
                refused = $"Matinee {existing} is installed in {existingFolder}, but that folder also holds other files. "
                    + "Move Matinee into a folder of its own to update it.";
            h.Ui.Error(UpdateFlow.Title, refused);
            return UpdateFlow.Failed;
        }
        // The update page has no Change folder: the registered install is updated where it is.
        if (existingFolder is not null && !UpdateFlow.SamePath(choice.Folder, existingFolder))
        {
            h.Ui.Error(UpdateFlow.Title, $"Matinee is installed in {existingFolder}, so setup updates it there.");
            return UpdateFlow.Cancelled;
        }
        var target = UpdateFlow.FullPath(choice.Folder);

        // One update of a folder at a time: while a banner update of this install runs, setup stays out (and the
        // other way round), so the two never stage into the same <install>.new-<version>. Held on this thread to the end.
        using var held = UpdateLock.TryTake(target);
        if (held is null)
        {
            h.Ui.Error(UpdateFlow.Title, $"Matinee in {target} is already being updated. Run setup again when it has finished.");
            return UpdateFlow.Cancelled;
        }

        // The registered install keeps its entry and shortcuts; a fresh or adopted folder gets them.
        Action record = existingFolder is not null
            ? () => h.Shell.UpdateVersion(target, version)
            : () => h.Shell.Register(target, version, FolderSize(target), choice.DesktopShortcut);

        // A Matinee folder with no entry is adopted: registered as it is if it's this version or newer.
        var list = InstallFolder.Inspect(target) == FolderKind.Matinee ? InstallFolder.ReadList(target) : null;
        if (list is not null && list.Version >= version)
        {
            return Record(() => h.Shell.Register(target, list.Version, FolderSize(target), choice.DesktopShortcut), target, h)
                ? OfferOpen(target, "Matinee is installed.", h)
                : UpdateFlow.Failed;
        }

        if (list is not null && !UpdateFlow.WaitForMatinee(null, target, h)) return UpdateFlow.Cancelled;
        var placed = PutInPlace(files, release, target, h, out var swap, out var writable);
        if (placed != UpdateFlow.Done) return placed;

        if (list is null)
            return Record(record, target, h) ? OfferOpen(target, "Matinee is installed.", h) : UpdateFlow.Failed;

        // An update (the registered install, or an adopted older folder) ends as update mode does: the previous
        // version stays beside it until the new one has started, and comes back if it doesn't.
        if (h.Ui.Done(UpdateFlow.Title, "Matinee is installed.", OpenLabel)
            && h.Processes.StartAndWatch(Path.Combine(target, UpdateFlow.ExeName), UpdateFlow.StartWatch) == LaunchOutcome.Failed)
            return UpdateFlow.RollBack(target, swap, writable, version, h);

        // Started, or Close (nothing to watch). An old folder the elevated swap made is left for the next elevated swap.
        if (writable && swap is { OldFolder.Length: > 0 }) UpdateFlow.DeleteQuietly(swap.OldFolder);
        return Record(record, target, h) ? UpdateFlow.Done : UpdateFlow.Failed;
    }

    /// <summary>Writes the installed-apps entry and shortcuts (or the entry's new version); false after showing why it couldn't.</summary>
    private static bool Record(Action record, string target, UpdaterHost h)
    {
        try
        {
            record();
            return true;
        }
        catch (Exception e)
        {
            h.Ui.Error(UpdateFlow.Title, $"Matinee is installed in {target}, but it couldn't be added to the Start menu "
                + "and the installed apps.\n\n" + e.Message);
            return false;
        }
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

    /// <summary>
    /// Extracts and swaps in-process when the folder is writable, otherwise through the elevated <c>swap</c> step.
    /// <paramref name="swap"/> says where the previous version went (null if the elevated helper's answer was lost).
    /// </summary>
    private static int PutInPlace(Unpacked files, VerifiedUpdate release, string target, UpdaterHost h,
        out SwapResult? swap, out bool writable)
    {
        swap = null;
        var version = release.Manifest.Version;
        writable = h.IsWritable(target);
        if (writable)
        {
            string? problem;
            using (var progress = h.Ui.Progress(UpdateFlow.Title, "Installing Matinee…"))
            {
                if (UpdateVerification.TryCheckFolder(release, target, out var update, out problem))
                    swap = UpdateFlow.SwapHere(update, target, progress, out problem);
            }
            if (swap is null)
            {
                h.Ui.Error(UpdateFlow.Title, problem!);
                return UpdateFlow.Failed;
            }
            return UpdateFlow.Done;
        }

        var code = UpdateFlow.SwapElevated(new UpdaterArgs(UpdaterMode.Swap, Install: target, Package: files.Package,
            Manifest: files.Manifest, Signature: files.Signature), h, out swap);
        if (code is null)
        {
            h.Ui.Error(UpdateFlow.Title, $"Matinee {version} wasn't installed, because admin rights weren't given.");
            return UpdateFlow.Cancelled;
        }
        // Otherwise the helper has shown its own error.
        return code == UpdateFlow.Done ? UpdateFlow.Done : UpdateFlow.Failed;
    }

    /// <summary>The last page: the text with Open Matinee / Close. Open starts Matinee normally; setup itself is never elevated.</summary>
    private static int OfferOpen(string folder, string text, UpdaterHost h)
    {
        if (!h.Ui.Done(UpdateFlow.Title, text, OpenLabel)) return UpdateFlow.Done;
        if (h.Processes.StartAndWatch(Path.Combine(folder, UpdateFlow.ExeName), UpdateFlow.StartWatch) == LaunchOutcome.Started)
            return UpdateFlow.Done;
        h.Ui.Error(UpdateFlow.Title, $"Matinee is installed in {folder}, but it didn't start.");
        return UpdateFlow.Failed;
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
