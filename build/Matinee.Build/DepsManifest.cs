using System.Text.Json;
using System.Text.Json.Serialization;

namespace Matinee.Build;

/// <summary>build/deps.json: the single pin for the build dependencies, per platform.</summary>
internal sealed class DepsManifest
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    [JsonPropertyName("repository")] public string Repository { get; init; } = "";
    [JsonPropertyName("platforms")] public Dictionary<string, PlatformPin> Platforms { get; init; } = [];

    public static DepsManifest Load(string path)
    {
        if (!File.Exists(path)) throw new BuildFailure($"no manifest at {path}");
        return JsonSerializer.Deserialize<DepsManifest>(File.ReadAllText(path), Options)
            ?? throw new BuildFailure($"{path} is empty");
    }

    public PlatformPin Pin(string platform, string manifestPath) =>
        Platforms.TryGetValue(platform, out var pin) ? pin : throw new BuildFailure($"{manifestPath} has no platform '{platform}'");
}

internal sealed class PlatformPin
{
    public string Release { get; init; } = "";
    public List<ArchivePin> Archives { get; init; } = [];
    /// <summary>Extra files fetched only with --with-sources (the shinchiro-era mpv source and recipe).</summary>
    public List<FilePin> Files { get; init; } = [];
    /// <summary>The deps release's source manifest: fetched, and every source it lists, only with --with-sources.</summary>
    public SourcesPin? Sources { get; init; }
}

internal sealed class SourcesPin
{
    public string Manifest { get; init; } = "";
    public string Sha256 { get; init; } = "";
}

internal sealed class ArchivePin
{
    public string Name { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public List<ExtractPin> Extract { get; init; } = [];
}

internal sealed class ExtractPin
{
    public string Path { get; init; } = "";
    public string To { get; init; } = "";
    public string Sha256 { get; init; } = "";
}

internal sealed class FilePin
{
    public string Name { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public string To { get; init; } = "";
}
