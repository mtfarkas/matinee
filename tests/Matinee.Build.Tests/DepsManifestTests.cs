using System.Text.Json;
using System.Text.RegularExpressions;

namespace Matinee.Build.Tests;

/// <summary>build/deps.json is the pin; the csproj and publish.ps1 keep last-line copies that must stay equal to it.</summary>
public class DepsManifestTests
{
    private static JsonElement Platform(string rid = "win-x64")
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Repo.PathOf("build/deps.json")));
        return doc.RootElement.GetProperty("platforms").GetProperty(rid).Clone();
    }

    private static string PublishScript => File.ReadAllText(Repo.PathOf("build/publish.ps1"));

    [Fact]
    public void ManifestDllHashMatchesCsprojAndPublishPins()
    {
        var dll = Platform().GetProperty("archives").EnumerateArray()
            .SelectMany(a => a.GetProperty("extract").EnumerateArray())
            .Single(e => e.GetProperty("to").GetString()!.EndsWith("libmpv-2.dll", StringComparison.Ordinal));
        var manifestHash = dll.GetProperty("sha256").GetString();

        var csproj = File.ReadAllText(Repo.PathOf("src/Matinee.Mpv/Matinee.Mpv.csproj"));
        var csprojHash = Regex.Match(csproj, @"<MpvDllSha256>([0-9a-fA-F]{64})</MpvDllSha256>").Groups[1].Value;
        var publishHash = Regex.Match(PublishScript, @"\$pinnedLibmpvSha256\s*=\s*'([0-9a-fA-F]{64})'").Groups[1].Value;

        Assert.Equal(csprojHash, manifestHash);
        Assert.Equal(publishHash, manifestHash);
    }

    [Fact]
    public void ManifestSourceFilesMatchPublishScript()
    {
        var manifest = Platform().GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("to").GetString()!.StartsWith("lib/mpv/source/", StringComparison.Ordinal))
            .Select(f => f.GetProperty("name").GetString()!)
            .Order().ToArray();
        var list = Regex.Match(PublishScript, @"\$sourceArchives\s*=\s*@\(([^)]*)\)").Groups[1].Value;
        var script = Regex.Matches(list, "'([^']+)'").Select(m => m.Groups[1].Value).Order().ToArray();

        Assert.NotEmpty(script);
        Assert.Equal(script, manifest);
    }

    [Fact]
    public void ManifestHashesAreLowercaseSha256()
    {
        var text = File.ReadAllText(Repo.PathOf("build/deps.json"));
        var hashes = Regex.Matches(text, @"""sha256""\s*:\s*""([^""]*)""").Select(m => m.Groups[1].Value).ToArray();

        Assert.NotEmpty(hashes);
        Assert.All(hashes, h => Assert.Matches("^[0-9a-f]{64}$", h));
    }
}
