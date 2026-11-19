using System.Security.Cryptography;
using System.Text.Json;
using Matinee.Build;

namespace Matinee.Build.Tests;

/// <summary>release-assets writes the checksums and the updater's manifest for a release's packages, and signs both.</summary>
public sealed class ReleaseAssetsTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee assets " + Guid.NewGuid().ToString("N"))).FullName;
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public void Dispose()
    {
        _key.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private string PrivatePem => _key.ExportPkcs8PrivateKeyPem();
    private string PublicPem => _key.ExportSubjectPublicKeyInfoPem();

    private void Zip(string name, int size) => File.WriteAllBytes(Path.Combine(_dir, name), Enumerable.Range(0, size).Select(i => (byte)i).ToArray());

    private void Run(string version = "0.6.0", string? privatePem = null, string? publicPem = null) =>
        ReleaseAssets.Run(_dir, version, privatePem ?? PrivatePem, publicPem ?? PublicPem, TextWriter.Null);

    private byte[] Read(string name) => File.ReadAllBytes(Path.Combine(_dir, name));

    [Fact]
    public void ManifestListsEveryPlatformWithItsSizeAndHash()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 100);
        Zip("Matinee-0.6.0-linux-x64.zip", 50);

        Run();

        using var manifest = JsonDocument.Parse(Read(ReleaseAssets.ManifestName));
        var root = manifest.RootElement;
        Assert.Equal(ReleaseAssets.Schema, root.GetProperty("schema").GetInt32());
        Assert.Equal("0.6.0", root.GetProperty("version").GetString());
        Assert.Equal("v0.6.0", root.GetProperty("tag").GetString());
        var packages = root.GetProperty("packages");
        Assert.Equal(["linux-x64", "win-x64"], packages.EnumerateObject().Select(p => p.Name));
        var win = packages.GetProperty("win-x64");
        Assert.Equal("Matinee-0.6.0-win-x64.zip", win.GetProperty("file").GetString());
        Assert.Equal(100, win.GetProperty("size").GetInt64());
        Assert.Equal(Files.Sha256(Path.Combine(_dir, "Matinee-0.6.0-win-x64.zip")), win.GetProperty("sha256").GetString());
    }

    [Fact]
    public void SumsAreInSha256sumFormat()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 10);

        Run();

        var sums = File.ReadAllText(Path.Combine(_dir, ReleaseAssets.SumsName));
        Assert.Equal($"{Files.Sha256(Path.Combine(_dir, "Matinee-0.6.0-win-x64.zip"))}  Matinee-0.6.0-win-x64.zip\n", sums);
    }

    [Fact]
    public void BothFilesAreSignedWithTheKey()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 10);

        Run();

        using var verifier = ECDsa.Create();
        verifier.ImportFromPem(PublicPem);
        foreach (var name in new[] { ReleaseAssets.ManifestName, ReleaseAssets.SumsName })
        {
            var data = Read(name);
            var signature = Read(name + ".sig");
            Assert.True(ReleaseAssets.Verify(verifier, data, signature), $"{name}.sig does not verify");
            data[0] ^= 1;
            Assert.False(ReleaseAssets.Verify(verifier, data, signature), $"{name}.sig verifies a changed file");
        }
    }

    [Fact]
    public void AKeyThatIsNotThePublicKeysPairFailsAndWritesNothing()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 10);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var failure = Assert.Throws<BuildFailure>(() => Run(privatePem: other.ExportPkcs8PrivateKeyPem()));

        Assert.Contains("not a pair", failure.Message);
        Assert.False(File.Exists(Path.Combine(_dir, ReleaseAssets.ManifestName)));
        Assert.False(File.Exists(Path.Combine(_dir, ReleaseAssets.SumsName)));
    }

    [Fact]
    public void AMissingOrPublicOnlySigningKeyFails()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 10);

        Assert.Contains("empty", Assert.Throws<BuildFailure>(() => Run(privatePem: "")).Message);
        Assert.Contains("no private part", Assert.Throws<BuildFailure>(() => Run(privatePem: PublicPem)).Message);
    }

    [Fact]
    public void AKeyOnAnotherCurveFails()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 10);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        var failure = Assert.Throws<BuildFailure>(() => Run(privatePem: p384.ExportPkcs8PrivateKeyPem()));

        Assert.Contains("P-256", failure.Message);
    }

    [Fact]
    public void AZipOfAnotherVersionFails()
    {
        Zip("Matinee-0.6.0-win-x64.zip", 10);
        Zip("Matinee-0.5.0-win-x64.zip", 10);

        var failure = Assert.Throws<BuildFailure>(() => Run());

        Assert.Contains("Matinee-0.5.0-win-x64.zip is not a package of 0.6.0", failure.Message);
    }

    [Fact]
    public void NoPackagesFails()
    {
        Assert.Contains("no packages", Assert.Throws<BuildFailure>(() => Run()).Message);
    }
}
