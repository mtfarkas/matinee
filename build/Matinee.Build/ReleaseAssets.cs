using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Matinee.Update;

namespace Matinee.Build;

/// <summary>
/// Writes the files that go with a release's packages, in the folder that holds them: SHA256SUMS.txt (sha256sum -c
/// format) and release.json, the manifest the app's update check reads, each with a detached signature (.sig). It checks first
/// that every zip there is a package of the version being released.
/// <para>
/// Signatures are ECDSA P-256 over SHA-256, DER-encoded, so .NET verifies them without a package and openssl can
/// check them too: <c>openssl dgst -sha256 -verify release-signing.pub.pem -signature release.json.sig release.json</c>.
/// The private key comes in as PEM (from the release job's secret). Each signature is verified against the committed
/// public key before anything is written, so a secret that doesn't match the key the app trusts fails the release.
/// </para>
/// </summary>
internal static class ReleaseAssets
{
    public const string ManifestName = "release.json";
    public const string SumsName = "SHA256SUMS.txt";
    public const int Schema = 1;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static void Run(string dir, string version, string privateKeyPem, string publicKeyPem, TextWriter log)
    {
        dir = Path.GetFullPath(dir);
        var packages = Packages(dir, version);
        CheckSetups(dir, version);

        var manifest = Utf8.GetBytes(Manifest(version, packages));

        using var signer = LoadKey(privateKeyPem, "the signing key", isPrivate: true);
        using var verifier = LoadKey(publicKeyPem, "the public key", isPrivate: false);
        var manifestSignature = SignChecked(signer, verifier, ManifestName, manifest);

        var sums = string.Concat(packages.Select(p => $"{p.Sha256}  {p.File}\n")
            .Concat(packages.Where(p => p.Installer is not null).Select(p => p.Installer!).OrderBy(i => i.File, StringComparer.Ordinal).Select(i => $"{i.Sha256}  {i.File}\n")));
        var sumsBytes = Utf8.GetBytes(sums);
        var sumsSignature = SignChecked(signer, verifier, SumsName, sumsBytes);

        // Everything is computed, signed and verified before anything is written to dir.
        Write(dir, ManifestName, manifest, log);
        Write(dir, ManifestName + ".sig", manifestSignature, log);
        Write(dir, SumsName, sumsBytes, log);
        Write(dir, SumsName + ".sig", sumsSignature, log);
    }

    private static byte[] SignChecked(ECDsa signer, ECDsa verifier, string name, byte[] bytes)
    {
        var signature = Sign(signer, bytes);
        if (!Verify(verifier, bytes, signature))
            throw new BuildFailure($"the signature of {name} does not verify with the public key; the signing key and the committed public key are not a pair");
        return signature;
    }

    private static void Write(string dir, string name, byte[] bytes, TextWriter log)
    {
        File.WriteAllBytes(Path.Combine(dir, name), bytes);
        log.WriteLine($"wrote {name}");
    }

    // A setup exe left from another version is a stray, like a stray zip; so is one of this version with no package
    // (it would be in SHA256SUMS.txt's folder but in neither file).
    private static void CheckSetups(string dir, string version)
    {
        var name = new Regex($"^Matinee-{Regex.Escape(version)}-([A-Za-z0-9.-]+)-setup\\.exe$", RegexOptions.CultureInvariant);
        foreach (var path in Directory.GetFiles(dir, "Matinee-*-setup.exe").Order(StringComparer.Ordinal))
        {
            var file = Path.GetFileName(path);
            var match = name.Match(file);
            if (!match.Success) throw new BuildFailure($"{file} is not a setup of {version} (expected Matinee-{version}-<platform>-setup.exe)");
            var zip = $"Matinee-{version}-{match.Groups[1].Value}.zip";
            if (!File.Exists(Path.Combine(dir, zip))) throw new BuildFailure($"{file} has no {zip} beside it");
        }
    }

    public static byte[] Sign(ECDsa key, byte[] data) =>
        key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    public static bool Verify(ECDsa key, byte[] data, byte[] signature) =>
        key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    private sealed record Package(string Platform, string File, long Size, string Sha256, Package? Installer = null);

    private static List<Package> Packages(string dir, string version)
    {
        if (!Directory.Exists(dir)) throw new BuildFailure($"no package folder at {dir}");
        var name = new Regex($"^Matinee-{Regex.Escape(version)}-([A-Za-z0-9.-]+)\\.zip$", RegexOptions.CultureInvariant);
        var packages = new List<Package>();
        foreach (var path in Directory.GetFiles(dir, "Matinee-*.zip").Order(StringComparer.Ordinal))
        {
            var file = Path.GetFileName(path);
            var match = name.Match(file);
            if (!match.Success) throw new BuildFailure($"{file} is not a package of {version} (expected Matinee-{version}-<platform>.zip)");
            var platform = match.Groups[1].Value;
            var setupName = $"Matinee-{version}-{platform}-setup.exe";
            var setupPath = Path.Combine(dir, setupName);
            Package? installer = null;
            if (File.Exists(setupPath))
                installer = new Package(platform, setupName, new FileInfo(setupPath).Length, Files.Sha256(setupPath));
            else if (platform.StartsWith("win-", StringComparison.Ordinal))
                throw new BuildFailure($"{file} has no {setupName} beside it (the package job builds it)");
            packages.Add(new Package(platform, file, new FileInfo(path).Length, Files.Sha256(path), installer));
        }
        if (packages.Count == 0) throw new BuildFailure($"no packages of {version} in {dir}");
        return packages;
    }

    private static string Manifest(string version, List<Package> packages)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            json.WriteStartObject();
            json.WriteNumber("schema", Schema);
            json.WriteString("version", version);
            json.WriteString("tag", "v" + version);
            json.WriteStartObject("packages");
            foreach (var package in packages)
            {
                json.WriteStartObject(package.Platform);
                json.WriteString("file", package.File);
                json.WriteNumber("size", package.Size);
                json.WriteString("sha256", package.Sha256);
                if (package.Installer is { } installer)
                {
                    json.WriteStartObject("installer");
                    json.WriteString("file", installer.File);
                    json.WriteNumber("size", installer.Size);
                    json.WriteString("sha256", installer.Sha256);
                    json.WriteEndObject();
                }
                json.WriteEndObject();
            }
            json.WriteEndObject();
            json.WriteEndObject();
        }
        return Utf8.GetString(stream.ToArray()) + "\n";
    }

    private static ECDsa LoadKey(string pem, string what, bool isPrivate)
    {
        if (string.IsNullOrWhiteSpace(pem)) throw new BuildFailure($"{what} is empty");
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(pem);
            var parameters = key.ExportParameters(includePrivateParameters: false);
            if (parameters.Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
                throw new BuildFailure($"{what} is not a P-256 key");
            if (isPrivate)
            {
                try { key.ExportParameters(includePrivateParameters: true); }
                catch (CryptographicException) { throw new BuildFailure($"{what} has no private part"); }
            }
            return key;
        }
        catch (ArgumentException e)
        {
            key.Dispose();
            throw new BuildFailure($"{what} is not a PEM EC key: {e.Message}");
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }
}
