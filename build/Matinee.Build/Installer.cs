using Matinee.Update;

namespace Matinee.Build;

/// <summary>
/// Compiles build/installer/Matinee.iss with Inno Setup 7's ISCC over the folder a previous <c>publish</c> left in
/// artifacts/publish/Matinee/, writing artifacts/Matinee-&lt;version&gt;-win-x64-setup.exe. The version comes from that
/// folder's file list, so the setup always matches what it packs.
/// </summary>
internal static class Installer
{
    private const string Platform = "win-x64";

    /// <summary>ISCC's arguments: quiet but for progress, the script's defines, then the script.</summary>
    public static IReadOnlyList<string> IsccArguments(string script, string version, string publishDir, string outputDir, string repoRoot) =>
        ["/Qp", $"/DAppVersion={version}", $"/DPublishDir={publishDir}", $"/DOutputDir={outputDir}", $"/DRepoRoot={repoRoot}", script];

    /// <summary>The explicit path, else the ISCC environment variable, else Inno Setup 7's default install folders.</summary>
    public static string FindIscc(string? explicitPath)
    {
        var tried = new List<string>();
        if (!string.IsNullOrEmpty(explicitPath))
        {
            if (File.Exists(explicitPath)) return explicitPath;
            tried.Add(explicitPath);
        }
        else
        {
            var candidates = new[]
            {
                Environment.GetEnvironmentVariable("ISCC"),
                InFolder(Environment.SpecialFolder.ProgramFiles),
                InFolder(Environment.SpecialFolder.ProgramFilesX86),
            };
            foreach (var candidate in candidates.Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (File.Exists(candidate)) return candidate!;
                tried.Add(candidate!);
            }
        }
        throw new BuildFailure($"ISCC.exe not found (tried {string.Join(", ", tried)}); install Inno Setup 7 or pass --iscc");
    }

    public static void Run(string? isccPath, TextWriter log)
    {
        var repo = Files.RepoRoot;
        var publishDir = Path.Combine(repo, "artifacts", "publish", "Matinee");
        if (!File.Exists(Path.Combine(publishDir, "Matinee.exe")))
            throw new BuildFailure($"no Matinee.exe in {publishDir}: run publish first");
        var listPath = Path.Combine(publishDir, FileList.Name);
        FileList list;
        try
        {
            list = FileList.Read(listPath);
        }
        catch (UpdateCheckException)
        {
            throw new BuildFailure($"{listPath} is missing or unreadable: run publish first");
        }
        var version = list.Version.ToString();

        var iscc = FindIscc(isccPath);
        var outputDir = Path.Combine(repo, "artifacts");
        var setup = Path.Combine(outputDir, $"Matinee-{version}-{Platform}-setup.exe");
        if (File.Exists(setup)) File.Delete(setup);

        var script = Path.Combine(repo, "build", "installer", "Matinee.iss");
        // Named after the script, not its first argument (/Qp).
        Processes.Exec(iscc, [.. IsccArguments(script, version, publishDir, outputDir, repo)], what: script);

        if (!File.Exists(setup)) throw new BuildFailure($"ISCC finished but {setup} was not written");
        log.WriteLine($"{setup} ({Math.Round(new FileInfo(setup).Length / 1048576.0, 1)} MB)");
    }

    private static string? InFolder(Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder);
        return path.Length == 0 ? null : Path.Combine(path, "Inno Setup 7", "ISCC.exe");
    }
}
