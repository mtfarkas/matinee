using System.Text.Json;
using System.Text.Json.Nodes;

namespace Matinee.Mpv.Tests.Support;

/// <summary>What a libmpv build can read: decoder driver names (with their codecs), lavf demuxers and protocols.
/// Saved as build/libmpv/baseline.json, every list sorted (ordinal), so a re-capture diffs cleanly.</summary>
public sealed record LibmpvCapabilities(
    IReadOnlyList<string> Decoders,
    IReadOnlyList<(string Codec, string Driver)> DecoderCodecs,
    IReadOnlyList<string> Demuxers,
    IReadOnlyList<string> Protocols)
{
    public static LibmpvCapabilities Read(MpvHandle mpv)
    {
        var decoders = mpv.GetMapList("decoder-list") ?? throw new InvalidOperationException("decoder-list unreadable");
        var pairs = decoders.Select(d => (Codec: d.GetValueOrDefault("codec") ?? "", Driver: d.GetValueOrDefault("driver") ?? ""))
            .Distinct().OrderBy(p => p.Driver, StringComparer.Ordinal).ThenBy(p => p.Codec, StringComparer.Ordinal).ToList();
        return new LibmpvCapabilities(
            Sorted(pairs.Select(p => p.Driver)),
            pairs,
            // lavf names a demuxer by all its formats ("matroska,webm", "mov,mp4,m4a,3gp,3g2,mj2"): one entry per format.
            Sorted((mpv.GetStringList("demuxer-lavf-list") ?? throw new InvalidOperationException("demuxer-lavf-list unreadable"))
                .SelectMany(d => d.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))),
            Sorted(mpv.GetStringList("protocol-list") ?? throw new InvalidOperationException("protocol-list unreadable")));
    }

    public static LibmpvCapabilities Load(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        IReadOnlyList<string> List(string name) => root[name]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        return new LibmpvCapabilities(List("decoders"), [], List("demuxers"), List("protocols"));
    }

    public void Save(string path)
    {
        var json = new JsonObject
        {
            ["decoders"] = new JsonArray(Decoders.Select(d => (JsonNode)d).ToArray()),
            ["demuxers"] = new JsonArray(Demuxers.Select(d => (JsonNode)d).ToArray()),
            ["protocols"] = new JsonArray(Protocols.Select(d => (JsonNode)d).ToArray()),
        };
        File.WriteAllText(path, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private static List<string> Sorted(IEnumerable<string> items) => items.Distinct().Order(StringComparer.Ordinal).ToList();
}

/// <summary>build/libmpv/dropped.json: entries deliberately missing from our libmpv, each with its reason.</summary>
public sealed record DroppedCapabilities(
    IReadOnlyDictionary<string, string> Decoders,
    IReadOnlyDictionary<string, string> Demuxers,
    IReadOnlyDictionary<string, string> Protocols)
{
    public static DroppedCapabilities Load(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        IReadOnlyDictionary<string, string> Map(string name) =>
            root[name]!.AsObject().ToDictionary(p => p.Key, p => p.Value?.GetValue<string>() ?? "", StringComparer.Ordinal);
        return new DroppedCapabilities(Map("decoders"), Map("demuxers"), Map("protocols"));
    }
}

public static class RepoFiles
{
    private static readonly Lazy<string> Root = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Matinee.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root (Matinee.slnx) not found");
    });

    public static string PathOf(string relative) => Path.Combine(Root.Value, relative);
}
