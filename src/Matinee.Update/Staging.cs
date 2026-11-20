using System.IO.Compression;
using System.Security.Cryptography;

namespace Matinee.Update;

/// <summary>Checks a downloaded package against the size and hash the signed manifest promised.</summary>
public static class PackageCheck
{
    /// <summary>Throws <see cref="UpdateCheckException"/> ("package") unless the file has exactly the expected size and SHA-256.</summary>
    public static void Verify(string zipPath, ManifestPackage expected)
    {
        try
        {
            if (new FileInfo(zipPath).Length != expected.Size) throw new UpdateCheckException("package");
            using var stream = File.OpenRead(zipPath);
            var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (!string.Equals(actual, expected.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new UpdateCheckException("package");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UpdateCheckException("package");
        }
    }
}

/// <summary>Unpacks a verified package next to the install folder, ready to be swapped into place.</summary>
public static class Staging
{
    private const string TopFolder = "Matinee/";

    /// <summary>
    /// Extracts the package's <c>Matinee/</c> folder into <c>&lt;parent&gt;\&lt;name&gt;.new-&lt;version&gt;</c> (replacing a
    /// stale one that holds a file list, stepping around one that doesn't) and returns that path. Throws
    /// <see cref="UpdateCheckException"/> ("package") for entries that escape the folder, a missing <c>Matinee.exe</c>,
    /// a file list of another version, or files that don't match the list (one missing, or one not on it). A failed
    /// extraction leaves nothing behind.
    /// </summary>
    public static string Extract(string zipPath, string installFolder, AppVersion version) =>
        Extract(zipPath, installFolder, version, folder => Directory.Delete(folder, true));

    internal static string Extract(string zipPath, string installFolder, AppVersion version, Action<string> delete)
    {
        var staging = StagingPath(installFolder, version);
        if (Directory.Exists(staging) && !TryDeleteStale(staging, delete))
        {
            // A folder we can't remove (something holds it open) or mustn't (it isn't ours): stage beside it instead.
            var stale = staging;
            for (var n = 2; Directory.Exists(staging); n++) staging = $"{stale}-{n}";
        }

        try
        {
            ExtractInto(zipPath, staging);
            var list = InstallFolder.ReadList(staging);
            if (list is null || list.Version != version) throw new UpdateCheckException("package");
            // Exactly the files on its list, Matinee.exe among them: what Inspect will call a Matinee folder after the swap.
            if (list.Files.Any(file => !File.Exists(Path.Combine(staging, file)))
                || InstallFolder.Inspect(staging) != FolderKind.Matinee)
                throw new UpdateCheckException("package");
            return staging;
        }
        catch (InvalidDataException)
        {
            DeleteQuietly(staging);
            throw new UpdateCheckException("package");
        }
        catch
        {
            DeleteQuietly(staging);
            throw;
        }
    }

    /// <summary>Deletes a stale staging folder, but only one of ours (it holds a file list). False if it is still there.</summary>
    private static bool TryDeleteStale(string folder, Action<string> delete)
    {
        if (!File.Exists(Path.Combine(folder, FileList.Name))) return false;
        try
        {
            delete(folder);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static string StagingPath(string installFolder, AppVersion version)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installFolder));
        return full + ".new-" + version;
    }

    private static void ExtractInto(string zipPath, string staging)
    {
        var root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(zipPath);

        // Validate every entry before writing anything.
        var plan = new List<(ZipArchiveEntry Entry, string Destination)>();
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            if (!name.StartsWith(TopFolder, StringComparison.Ordinal) || Path.IsPathRooted(name)
                || name.Split('/', '\\').Any(part => part == ".."))
                throw new UpdateCheckException("package");

            var relative = name[TopFolder.Length..];
            if (relative.Length == 0) continue;
            var destination = Path.GetFullPath(Path.Combine(staging, relative));
            if (!destination.StartsWith(root, StringComparison.Ordinal)) throw new UpdateCheckException("package");
            plan.Add((entry, destination));
        }

        Directory.CreateDirectory(staging);
        foreach (var (entry, destination) in plan)
        {
            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(destination);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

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
