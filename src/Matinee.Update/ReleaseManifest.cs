using System.Text.Json;

namespace Matinee.Update;

/// <summary>The release manifest, or its signature, could not be trusted or understood.</summary>
public sealed class UpdateCheckException(string message) : Exception(message);

/// <summary>
/// One downloadable file in a release: its name, its size in bytes and its SHA-256 (hex). A platform's package is the zip
/// and carries the setup exe as <see cref="Installer"/>; the installer itself has none.
/// </summary>
public sealed record ManifestPackage(string File, long Size, string Sha256, ManifestPackage? Installer = null);

/// <summary>
/// The contents of <c>release.json</c> (schema 1): the version, its tag and a package per platform. Parsed with
/// <see cref="JsonDocument"/> rather than a reflection serializer so it stays AOT-compatible.
/// </summary>
public sealed record ReleaseManifest(AppVersion Version, string Tag, IReadOnlyDictionary<string, ManifestPackage> Packages)
{
    public const int SupportedSchema = 1;

    public static ReleaseManifest Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new UpdateCheckException("manifest is not an object");

            if (!root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number
                || !schema.TryGetInt32(out var schemaNumber) || schemaNumber != SupportedSchema)
                throw new UpdateCheckException("unsupported manifest schema");

            if (!AppVersion.TryParse(Text(root, "version"), out var version))
                throw new UpdateCheckException("bad version");
            var tag = Text(root, "tag") ?? throw new UpdateCheckException("manifest has no tag");

            if (!root.TryGetProperty("packages", out var packages) || packages.ValueKind != JsonValueKind.Object)
                throw new UpdateCheckException("manifest has no packages");

            var result = new Dictionary<string, ManifestPackage>(StringComparer.Ordinal);
            foreach (var entry in packages.EnumerateObject())
            {
                var package = entry.Value;
                if (package.ValueKind != JsonValueKind.Object)
                    throw new UpdateCheckException($"package {entry.Name} is malformed");
                var parsed = ReadFile(package) ?? throw new UpdateCheckException($"package {entry.Name} is missing a field");
                if (package.TryGetProperty("installer", out var installer))
                {
                    var installerFile = installer.ValueKind == JsonValueKind.Object ? ReadFile(installer) : null;
                    parsed = parsed with { Installer = installerFile
                        ?? throw new UpdateCheckException($"package {entry.Name} has a malformed installer") };
                }
                result[entry.Name] = parsed;
            }

            return new ReleaseManifest(version, tag, result);
        }
        catch (JsonException e)
        {
            throw new UpdateCheckException("manifest is not valid JSON: " + e.Message);
        }
    }

    private static ManifestPackage? ReadFile(JsonElement element)
    {
        var file = Text(element, "file");
        var sha256 = Text(element, "sha256");
        if (file is null || sha256 is null
            || !element.TryGetProperty("size", out var size) || size.ValueKind != JsonValueKind.Number
            || !size.TryGetInt64(out var sizeNumber))
            return null;
        return new ManifestPackage(file, sizeNumber, sha256);
    }

    private static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
