using System.IO.Compression;
using Matinee.Update;

namespace Matinee.Build;

/// <summary>The shape of a package: the file list the updater reads, and the zip with its top-level Matinee/ folder.</summary>
internal static class PackageLayout
{
    public const string TopFolder = "Matinee";

    /// <summary>Writes matinee-files.txt into <paramref name="folder"/>: the version, then every other file in it. Call it after the last copy.</summary>
    public static void WriteFileList(string folder, string version)
    {
        if (!AppVersion.TryParse(version, out var parsed)) throw new BuildFailure($"'{version}' is not a version (x.y.z)");
        FileList.Build(folder, parsed).Write(Path.Combine(folder, FileList.Name));
    }

    /// <summary>Zips <paramref name="folder"/>'s files, every one under a top-level <c>Matinee/</c> entry.</summary>
    public static void Zip(string folder, string zipPath)
    {
        folder = Path.GetFullPath(folder);
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var entry = TopFolder + "/" + Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
        }
    }
}
