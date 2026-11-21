using System.Text.RegularExpressions;

namespace Matinee.Build.Libmpv;

/// <summary>
/// The libmpv-apply-pins command: rewrites a (patched) shinchiro recipe checkout so every target fetches exactly its
/// pin — git targets check out the pinned commit (<c>GIT_TAG &lt;commit&gt;</c>, no shallow clone, which can't reach an
/// arbitrary commit), archive targets carry the pinned URL and <c>URL_HASH SHA256=</c>. It fails on a target without a
/// pin, a pin of the wrong type, a recipe commit other than the pinned one, and any fetch outside ExternalProject's
/// GIT/URL lines (curl, wget, git clone, file(DOWNLOAD)), which nothing could pin.
/// </summary>
internal static partial class ApplyPins
{
    public static void Run(string recipeDir, string recipeCommit, string pinsFile, TextWriter log)
    {
        var pins = Pins.Load(pinsFile);
        if (!string.Equals(pins.Recipe.Commit, recipeCommit, StringComparison.OrdinalIgnoreCase))
            throw new BuildFailure($"the recipe is at {recipeCommit}, but {pinsFile} pins {pins.Recipe.Commit}");

        CheckForUnpinnedFetches(recipeDir);

        var packages = Recipe.Read(recipeDir);
        foreach (var group in packages.GroupBy(p => p.File))
        {
            var path = Path.Combine(recipeDir, group.Key);
            var text = File.ReadAllText(path);
            foreach (var block in Recipe.Blocks(text).ToList())
            {
                var name = BlockName().Match(block).Groups[1].Value;
                var package = group.FirstOrDefault(p => p.Name == name);
                if (package is null) continue; // fetches nothing
                if (!pins.Packages.TryGetValue(name, out var pin))
                    throw new BuildFailure($"{group.Key}: target '{name}' has no pin in {pinsFile}; re-run libmpv-pin");
                var expected = package.GitRepository is not null ? PackagePin.Git : PackagePin.Archive;
                if (pin.Type != expected)
                    throw new BuildFailure($"{group.Key}: target '{name}' fetches by {expected}, but its pin is {pin.Type}; re-run libmpv-pin");
                text = text.Replace(block, pin.Type == PackagePin.Git ? PinGit(block, pin) : PinArchive(block, pin), StringComparison.Ordinal);
            }
            File.WriteAllText(path, text);
        }
        foreach (var unused in pins.Packages.Keys.Except(packages.Select(p => p.Name), StringComparer.Ordinal))
            log.WriteLine($"pin '{unused}' isn't used by this recipe");
        log.WriteLine($"pinned {packages.Count} targets in {recipeDir}");
    }

    private static string PinGit(string block, PackagePin pin)
    {
        block = Line(block, "GIT_SHALLOW", null);
        // With either of these, shinchiro's force_rebuild_git resets the clone to a branch (@{u} or the reset ref),
        // moving it off the pinned commit; without them it leaves a commit checkout alone.
        block = Line(block, "GIT_REMOTE_NAME", null);
        block = Line(block, "GIT_RESET", null);
        block = DepthFlag().Replace(block, "");
        block = EmptyCloneFlags().Replace(block, "");
        return Line(block, "GIT_TAG", pin.Commit!, after: "GIT_REPOSITORY");
    }

    private static string PinArchive(string block, PackagePin pin)
    {
        block = Line(block, "URL", pin.Url);
        return Line(block, "URL_HASH", "SHA256=" + pin.Sha256, after: "URL");
    }

    /// <summary>Sets (or, with a null value, removes) a <c>KEY value</c> line in the block; adds it after the
    /// <paramref name="after"/> line, with the same indent, when it's missing.</summary>
    private static string Line(string block, string key, string? value, string? after = null)
    {
        var existing = new Regex($@"^([ \t]*){key}[ \t]+\S.*\n", RegexOptions.Multiline);
        var m = existing.Match(block);
        if (m.Success) return block.Remove(m.Index, m.Length).Insert(m.Index, value is null ? "" : $"{m.Groups[1].Value}{key} {value}\n");
        if (value is null || after is null) return block;
        var anchor = new Regex($@"^([ \t]*){after}[ \t]+\S.*\n", RegexOptions.Multiline).Match(block);
        if (!anchor.Success) throw new BuildFailure($"no {after} line to put {key} after in:\n{block}");
        return block.Insert(anchor.Index + anchor.Length, $"{anchor.Groups[1].Value}{key} {value}\n");
    }

    private static void CheckForUnpinnedFetches(string recipeDir)
    {
        foreach (var sub in new[] { "packages", "toolchain" })
        {
            var dir = Path.Combine(recipeDir, sub);
            if (!Directory.Exists(dir)) continue;
            foreach (var path in Directory.GetFiles(dir, "*.cmake", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var lines = File.ReadAllLines(path);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (UnpinnedFetch().IsMatch(lines[i]))
                        throw new BuildFailure($"{Path.GetRelativePath(recipeDir, path).Replace('\\', '/')}:{i + 1}: fetches something no pin covers: {lines[i].Trim()}");
                }
            }
        }
    }

    [GeneratedRegex(@"ExternalProject_Add\s*\(\s*([^\s)]+)")]
    private static partial Regex BlockName();

    [GeneratedRegex(@"[ \t]*--depth[= ]\d+")]
    private static partial Regex DepthFlag();

    [GeneratedRegex(@"^[ \t]*GIT_CLONE_FLAGS[ \t]+""""[ \t]*\n", RegexOptions.Multiline)]
    private static partial Regex EmptyCloneFlags();

    [GeneratedRegex(@"\b(curl|wget)\s+(-|https?://)|\bgit\s+clone\b|\bfile\s*\(\s*DOWNLOAD\b")]
    private static partial Regex UnpinnedFetch();
}
