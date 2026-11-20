using System.Text;

namespace Matinee.Update;

/// <summary>
/// The list of files in a Matinee package (<c>matinee-files.txt</c>): a <c>version=x.y.z</c> first line, then one
/// relative path per line, <c>/</c>-separated and sorted ordinally. The list never names itself.
/// </summary>
public sealed record FileList(AppVersion Version, IReadOnlyList<string> Files)
{
    public const string Name = "matinee-files.txt";

    private const string VersionPrefix = "version=";

    /// <summary>Reads a file list; throws <see cref="UpdateCheckException"/> if it is missing or malformed.</summary>
    public static FileList Read(string path)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(path, Encoding.UTF8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UpdateCheckException("file list");
        }

        if (lines.Length == 0 || !lines[0].StartsWith(VersionPrefix, StringComparison.Ordinal)
            || !AppVersion.TryParse(lines[0][VersionPrefix.Length..].Trim(), out var version))
            throw new UpdateCheckException("file list");

        var files = new List<string>();
        foreach (var raw in lines.Skip(1))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            // Entries are later deleted or renamed, so they must stay inside the folder.
            if (line.StartsWith('/') || line.Contains('\\') || line.Contains(':')
                || line.Split('/').Any(part => part is "" or "." or ".."))
                throw new UpdateCheckException("file list");
            files.Add(line);
        }

        return new FileList(version, files);
    }

    /// <summary>Lists every file under <paramref name="folder"/>, recursively, except the list itself.</summary>
    public static FileList Build(string folder, AppVersion version)
    {
        var root = Path.GetFullPath(folder);
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(relative => relative != Name)
            .Order(StringComparer.Ordinal)
            .ToList();
        return new FileList(version, files);
    }

    public void Write(string path)
    {
        var text = new StringBuilder().Append(VersionPrefix).Append(Version).Append('\n');
        foreach (var file in Files) text.Append(file).Append('\n');
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }
}
