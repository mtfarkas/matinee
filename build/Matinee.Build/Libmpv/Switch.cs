using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SharpCompress.Archives;

namespace Matinee.Build.Libmpv;

/// <summary>
/// The libmpv-switch command: points build/deps.json's win-x64 pin at a newly published libmpv deps release (its release
/// tag, the DLL archive and the DLL inside it, and the source manifest), and Matinee.Mpv.csproj's MpvDllSha256 at the
/// new DLL. The old pin's extra files are dropped: the new release's sources are all listed in its manifest. Nothing is
/// written unless the archive holds libmpv-2.dll at its root.
/// </summary>
internal static partial class Switch
{
    private const string Platform = "win-x64";
    private const string Dll = "libmpv-2.dll";

    public static void Run(string release, string archive, string sums, string depsFile, string csprojFile)
    {
        var dllHash = DllHash(archive);

        var deps = JsonNode.Parse(File.ReadAllText(depsFile))!.AsObject();
        var platforms = deps["platforms"]!.AsObject();
        platforms[Platform] = new JsonObject
        {
            ["release"] = release,
            ["archives"] = new JsonArray(new JsonObject
            {
                ["name"] = Path.GetFileName(archive),
                ["sha256"] = Files.Sha256(archive),
                ["extract"] = new JsonArray(new JsonObject { ["path"] = Dll, ["to"] = $"lib/mpv/{Dll}", ["sha256"] = dllHash }),
            }),
            ["sources"] = new JsonObject { ["manifest"] = Path.GetFileName(sums), ["sha256"] = Files.Sha256(sums) },
        };

        var csproj = File.ReadAllText(csprojFile);
        if (!MpvDllSha256().IsMatch(csproj)) throw new BuildFailure($"no <MpvDllSha256> in {csprojFile}");

        File.WriteAllText(depsFile, deps.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n");
        File.WriteAllText(csprojFile, MpvDllSha256().Replace(csproj, $"<MpvDllSha256>{dllHash}</MpvDllSha256>", 1));
    }

    private static string DllHash(string archive)
    {
        // Our own libmpv archives are 7z with a large LZMA dictionary (see FetchDeps).
        SharpCompress.Common.DictionarySizeLimits.Lzma = SharpCompress.Common.DictionarySizeLimits.Lzma2 = 256L * 1024 * 1024;
        using var opened = ArchiveFactory.OpenArchive(archive);
        var entry = opened.Entries.FirstOrDefault(e => !e.IsDirectory && (e.Key ?? "").Replace('\\', '/').TrimStart('/') == Dll)
            ?? throw new BuildFailure($"{Path.GetFileName(archive)} has no {Dll} at its root");
        using var stream = entry.OpenEntryStream();
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream));
    }

    [GeneratedRegex("<MpvDllSha256>[0-9a-fA-F]{64}</MpvDllSha256>")]
    private static partial Regex MpvDllSha256();
}
