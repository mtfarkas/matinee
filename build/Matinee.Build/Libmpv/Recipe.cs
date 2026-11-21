using System.Text.RegularExpressions;

namespace Matinee.Build.Libmpv;

/// <summary>One source a shinchiro recipe target fetches: a git repository (with an optional tag/branch) or an archive
/// URL (with an optional <c>URL_HASH</c> such as <c>SHA256=…</c>). Named by the ExternalProject target, since one file can
/// declare several targets. <see cref="Submodules"/> is false when the recipe sets <c>GIT_SUBMODULES ""</c>.</summary>
internal sealed record RecipePackage(
    string Name, string Group, string File, string? GitRepository, string? GitTag, bool Submodules, string? Url, string? UrlHash);

/// <summary>Reads the fetch lines of every <c>ExternalProject_Add</c> in a shinchiro mpv-winbuild-cmake checkout:
/// <c>packages/*.cmake</c> (group "library") and <c>toolchain/**/*.cmake</c> (group "toolchain"). Targets that fetch
/// nothing (<c>DOWNLOAD_COMMAND ""</c>, a second target on an already fetched source) are left out.</summary>
internal static partial class Recipe
{
    public static IReadOnlyList<RecipePackage> Read(string recipeDir)
    {
        var packages = new List<RecipePackage>();
        foreach (var (group, sub) in new[] { ("library", "packages"), ("toolchain", "toolchain") })
        {
            var dir = Path.Combine(recipeDir, sub);
            if (!Directory.Exists(dir)) continue;
            foreach (var path in Directory.GetFiles(dir, "*.cmake", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(recipeDir, path).Replace('\\', '/');
                foreach (var block in Blocks(File.ReadAllText(path)))
                {
                    var name = Name().Match(block).Groups[1].Value;
                    var git = Value(block, "GIT_REPOSITORY");
                    var url = Value(block, "URL");
                    if (git is null && url is null) continue;
                    packages.Add(new RecipePackage(name, group, relative, git, Value(block, "GIT_TAG"),
                        !EmptySubmodules().IsMatch(block), url, Value(block, "URL_HASH")));
                }
            }
        }
        return packages;
    }

    /// <summary>The text of each <c>ExternalProject_Add( … )</c> call, parentheses balanced (quoted ones ignored).</summary>
    internal static IEnumerable<string> Blocks(string text)
    {
        foreach (Match start in Start().Matches(text))
        {
            var depth = 0;
            var quoted = false;
            for (var i = start.Index + start.Length - 1; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '"' && text[i - 1] != '\\') quoted = !quoted;
                if (quoted) continue;
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0)
                {
                    yield return text[start.Index..(i + 1)];
                    break;
                }
            }
        }
    }

    private static string? Value(string block, string key)
    {
        var m = Regex.Match(block, $@"^\s*{key}\s+(""[^""]*""|\S+)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        return m.Success ? m.Groups[1].Value.Trim('"') : null;
    }

    [GeneratedRegex(@"ExternalProject_Add\s*\(")]
    private static partial Regex Start();

    [GeneratedRegex(@"ExternalProject_Add\s*\(\s*([^\s)]+)")]
    private static partial Regex Name();

    [GeneratedRegex(@"^\s*GIT_SUBMODULES\s+""""\s*$", RegexOptions.Multiline)]
    private static partial Regex EmptySubmodules();
}
