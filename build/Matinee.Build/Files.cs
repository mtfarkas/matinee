using System.Security.Cryptography;

namespace Matinee.Build;

internal static class Files
{
    /// <summary>The repository root: the nearest folder above the tool (or the working directory) holding Matinee.slnx.</summary>
    public static string RepoRoot { get; } = FindRoot();

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>True when the file exists and has the given SHA-256.</summary>
    public static bool IsPinned(string path, string sha256) => File.Exists(path) && Sha256(path) == sha256;

    /// <summary>Copies a verified file into place: to a temp name beside the target first, so the target is never half-written.</summary>
    public static void Install(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        var temp = to + ".fetch-tmp";
        File.Copy(from, temp, overwrite: true);
        File.Move(temp, to, overwrite: true);
    }

    /// <summary>The first executable called <paramref name="name"/> on PATH, or null.</summary>
    public static string? FindTool(string name)
    {
        var extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : [""];
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(dir, name + extension);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static string FindRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Matinee.slnx"))) return dir.FullName;
            }
        }
        throw new BuildFailure("Matinee.slnx not found above the build tool or the working directory");
    }
}
