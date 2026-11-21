using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace Matinee.Build.Libmpv;

/// <summary>
/// The libmpv-sources command: after a build, writes the exact source set of the libmpv it produced into one folder.
/// Shinchiro's recipe, run with SINGLE_SOURCE_LOCATION, keeps each recipe file's source in its own folder there: a git
/// clone (SOURCE_DIR) or the downloaded archive (DOWNLOAD_DIR). For every "library" target this build fetched (it left a
/// download stamp under <c>&lt;build&gt;/packages/&lt;name&gt;-prefix/src/&lt;name&gt;-stamp/</c>; the recipe declares more
/// libraries than mpv needs):
/// git → <c>&lt;name&gt;-&lt;commit12&gt;.tar.gz</c> of the pinned commit (with each submodule at its recorded commit when the
/// pin says so); archive → the downloaded file, checked against its pin. Then the recipe as built
/// (<c>recipe-&lt;commit12&gt;.tar.gz</c>, after our patches and the pins), pins.json, our patches, and SHA256SUMS over all
/// of it. Toolchain targets are pinned but not collected (see THIRD-PARTY-NOTICES.md).
/// </summary>
internal static class CollectSources
{
    public static void Run(string sourcesDir, string buildDir, string pinsFile, string recipeDir, string patchesDir, string outDir, TextWriter log)
    {
        var pins = Pins.Load(pinsFile);
        if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        Directory.CreateDirectory(outDir);

        foreach (var package in Recipe.Read(recipeDir).Where(p => p.Group == "library"))
        {
            var stamp = Path.Combine(buildDir, "packages", $"{package.Name}-prefix", "src", $"{package.Name}-stamp", $"{package.Name}-download");
            if (!File.Exists(stamp))
            {
                log.WriteLine($"skipped {package.Name}: not part of this build");
                continue;
            }
            if (!pins.Packages.TryGetValue(package.Name, out var pin)) throw new BuildFailure($"'{package.Name}' has no pin in {pinsFile}");
            var stem = Path.GetFileNameWithoutExtension(package.File);
            var dir = Path.Combine(sourcesDir, stem);
            if (!Directory.Exists(dir)) throw new BuildFailure($"'{package.Name}' was not fetched: no {dir}");
            if (pin.Type == PackagePin.Git)
            {
                var top = $"{package.Name}-{pin.Commit![..12]}";
                WriteGitArchive(dir, pin.Commit!, pin.Submodules, top, Path.Combine(outDir, top + ".tar.gz"), package.Name);
            }
            else
            {
                var name = Path.GetFileName(new Uri(pin.Url).AbsolutePath);
                var file = Path.Combine(dir, name);
                if (!File.Exists(file)) throw new BuildFailure($"'{package.Name}': {name} is not in {dir}");
                var hash = Files.Sha256(file);
                if (hash != pin.Sha256) throw new BuildFailure($"'{package.Name}': {name} has sha256 {hash}, but its pin is {pin.Sha256}");
                File.Copy(file, Path.Combine(outDir, name));
            }
            log.WriteLine($"collected {package.Name}");
        }

        var recipeTop = $"recipe-{pins.Recipe.Commit[..12]}";
        WriteDirectoryArchive(recipeDir, recipeTop, Path.Combine(outDir, recipeTop + ".tar.gz"));
        File.Copy(pinsFile, Path.Combine(outDir, "pins.json"));
        if (Directory.Exists(patchesDir))
            foreach (var patch in Directory.GetFiles(patchesDir, "*.patch")) File.Copy(patch, Path.Combine(outDir, Path.GetFileName(patch)));

        var sums = new StringBuilder();
        foreach (var file in Directory.GetFiles(outDir).Order(StringComparer.Ordinal))
            sums.Append(Files.Sha256(file)).Append("  ").Append(Path.GetFileName(file)).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "SHA256SUMS"), sums.ToString());
        log.WriteLine($"{outDir}: {Directory.GetFiles(outDir).Length} files");
    }

    private static void WriteGitArchive(string repo, string commit, bool submodules, string top, string outFile, string name)
    {
        if (Run(repo, "cat-file", "-e", commit + "^{commit}").ExitCode != 0)
            throw new BuildFailure($"'{name}': the pinned commit {commit} isn't in {repo}");
        using var gz = new GZipStream(File.Create(outFile), CompressionLevel.SmallestSize);
        using var writer = new TarWriter(gz, TarEntryFormat.Pax);
        AppendTree(writer, repo, commit, top, submodules, name);
    }

    /// <summary>Copies <c>git archive</c> of one commit into the tar under <paramref name="prefix"/>, then each submodule
    /// (gitlink in that commit's tree) from its checkout below the repository, recursively.</summary>
    private static void AppendTree(TarWriter writer, string repo, string commit, string prefix, bool submodules, string name)
    {
        using (var archive = Start(repo, "archive", "--format=tar", $"--prefix={prefix}/", commit))
        {
            using var reader = new TarReader(archive.StandardOutput.BaseStream);
            while (reader.GetNextEntry(copyData: true) is { } entry)
            {
                if (entry.EntryType == TarEntryType.GlobalExtendedAttributes) continue; // git's commit-id header
                writer.WriteEntry(entry);
            }
            // TarReader stops at the first end-of-archive block; git still writes the rest of its padding, and would block
            // on a full pipe if nobody read it.
            archive.StandardOutput.BaseStream.CopyTo(Stream.Null);
            archive.WaitForExit();
            if (archive.ExitCode != 0) throw new BuildFailure($"'{name}': git archive {commit} failed in {repo}");
        }
        if (!submodules) return;
        var tree = Capture(repo, "ls-tree", "-r", "-z", commit);
        foreach (var line in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var (meta, path) = (line[..line.IndexOf('\t')], line[(line.IndexOf('\t') + 1)..]);
            var fields = meta.Split(' ');
            if (fields[1] != "commit") continue;
            var subRepo = Path.Combine(repo, path);
            if (Run(subRepo, "cat-file", "-e", fields[2] + "^{commit}").ExitCode != 0)
                throw new BuildFailure($"'{name}': submodule {path} at {fields[2]} isn't checked out in {subRepo}");
            AppendTree(writer, subRepo, fields[2], $"{prefix}/{path}", submodules: true, name);
        }
    }

    private static void WriteDirectoryArchive(string dir, string top, string outFile)
    {
        using var gz = new GZipStream(File.Create(outFile), CompressionLevel.SmallestSize);
        using var writer = new TarWriter(gz, TarEntryFormat.Pax);
        foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(dir, file).Replace('\\', '/');
            if (relative == ".git" || relative.StartsWith(".git/", StringComparison.Ordinal)) continue;
            writer.WriteEntry(file, $"{top}/{relative}");
        }
    }

    private static Process Start(string dir, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        var process = Process.Start(start)!;
        _ = process.StandardError.ReadToEndAsync();
        return process;
    }

    private static (int ExitCode, string Output) Run(string dir, params string[] args)
    {
        if (!Directory.Exists(dir)) return (-1, "");
        using var p = Start(dir, args);
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output);
    }

    private static string Capture(string dir, params string[] args)
    {
        var (code, output) = Run(dir, args);
        if (code != 0) throw new BuildFailure($"git {string.Join(' ', args)} failed in {dir}");
        return output;
    }
}
