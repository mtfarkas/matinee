using System.Text.Json;
using System.Text.Json.Serialization;

namespace Matinee.Build.Libmpv;

/// <summary>
/// build/libmpv/pins.json: the recipe commit and, for every target it fetches, the exact source. Each source has
/// Flatpak's shape — <c>type</c> "git" with <c>url</c>, <c>tag</c> (what the recipe named, if anything) and <c>commit</c>,
/// or "archive" with <c>url</c> and <c>sha256</c> — so a Flatpak manifest for the Linux port can be checked against it.
/// Written sorted and indented, so a re-pin diffs cleanly.
/// </summary>
internal sealed class Pins
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public RecipePin Recipe { get; init; } = new();
    public SortedDictionary<string, PackagePin> Packages { get; init; } = new(StringComparer.Ordinal);

    public static Pins Load(string path)
    {
        if (!File.Exists(path)) throw new BuildFailure($"no pins at {path}");
        var pins = JsonSerializer.Deserialize<Pins>(File.ReadAllText(path), Json) ?? throw new BuildFailure($"{path} is empty");
        return new Pins { Recipe = pins.Recipe, Packages = new SortedDictionary<string, PackagePin>(pins.Packages, StringComparer.Ordinal) };
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json).Replace("\r\n", "\n") + "\n");
    }
}

internal sealed class RecipePin
{
    public string Repository { get; init; } = "";
    public string Commit { get; init; } = "";
    /// <summary>When set, every git ref was resolved to its commit as of this time (ISO 8601), not to today's head:
    /// the recipe's own build date gives a set of revisions that is known to build together.</summary>
    public string? AsOf { get; init; }
}

internal sealed class PackagePin
{
    public const string Git = "git";
    public const string Archive = "archive";

    /// <summary>"library" (built into libmpv; its source is published) or "toolchain" (pinned, source not published).</summary>
    public string Group { get; init; } = "";
    public string Type { get; init; } = "";
    public string Url { get; init; } = "";
    public string? Tag { get; init; }
    public string? Commit { get; init; }
    /// <summary>Git only: the recipe initialises submodules and the repository has some, so the source includes them.</summary>
    public bool Submodules { get; init; }
    public string? Sha256 { get; init; }
}
