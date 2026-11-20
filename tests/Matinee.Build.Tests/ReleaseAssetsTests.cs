using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Matinee.Build;
using Matinee.Update;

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

    private void PackageZip(string name, bool withUpdater = true, int padding = 3)
    {
        using var archive = ZipFile.Open(Path.Combine(_dir, name), ZipArchiveMode.Create);
        void Add(string entry, string text) { using var w = new StreamWriter(archive.CreateEntry(entry).Open()); w.Write(text); }
        Add("Matinee/Matinee.exe", new string('a', padding));
        if (withUpdater) Add("Matinee/Matinee.Updater.exe", "updater exe bytes");
    }

    private string PrivatePem => _key.ExportPkcs8PrivateKeyPem();
    private string PublicPem => _key.ExportSubjectPublicKeyInfoPem();

    // A Windows package always carries the updater (setup is built from it); other platforms' don't.
    private void Zip(string name, int size) => PackageZip(name, withUpdater: name.Contains("-win-"), padding: size);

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
        Assert.Equal(new FileInfo(Path.Combine(_dir, "Matinee-0.6.0-win-x64.zip")).Length, win.GetProperty("size").GetInt64());
        Assert.Equal(Files.Sha256(Path.Combine(_dir, "Matinee-0.6.0-win-x64.zip")), win.GetProperty("sha256").GetString());
    }

    [Fact]
    public void SumsAreInSha256sumFormat()
    {
        Zip("Matinee-0.6.0-linux-x64.zip", 10);

        Run();

        var sums = File.ReadAllText(Path.Combine(_dir, ReleaseAssets.SumsName));
        Assert.Equal($"{Files.Sha256(Path.Combine(_dir, "Matinee-0.6.0-linux-x64.zip"))}  Matinee-0.6.0-linux-x64.zip\n", sums);
    }

    [Fact]
    public void ReleaseAssetsBuildsASetupExeWhoseBundleVerifies()
    {
        PackageZip("Matinee-0.6.0-win-x64.zip");

        Run();

        var setup = Path.Combine(_dir, "Matinee-0.6.0-win-x64-setup.exe");
        var payload = SetupBundle.TryRead(setup);
        Assert.NotNull(payload);
        Assert.Equal(Read(ReleaseAssets.ManifestName), payload.Manifest);
        Assert.Equal(Read(ReleaseAssets.ManifestName + ".sig"), payload.Signature);
        using var verifier = ECDsa.Create();
        verifier.ImportFromPem(PublicPem);
        Assert.True(ReleaseAssets.Verify(verifier, payload.Manifest, payload.Signature));
        Assert.StartsWith("updater exe bytes", File.ReadAllText(setup));
        var extracted = Path.Combine(_dir, "extracted.zip");
        payload.ExtractZip(setup, extracted);
        Assert.Equal(Files.Sha256(Path.Combine(_dir, "Matinee-0.6.0-win-x64.zip")), Files.Sha256(extracted));
    }

    [Fact]
    public void SumsListTheSetupExe()
    {
        PackageZip("Matinee-0.6.0-win-x64.zip");

        Run();

        var zip = "Matinee-0.6.0-win-x64.zip";
        var setup = "Matinee-0.6.0-win-x64-setup.exe";
        Assert.Equal($"{Files.Sha256(Path.Combine(_dir, zip))}  {zip}\n{Files.Sha256(Path.Combine(_dir, setup))}  {setup}\n",
            File.ReadAllText(Path.Combine(_dir, ReleaseAssets.SumsName)));
    }

    [Fact]
    public void ANonWindowsPackageWithoutTheUpdaterGetsNoSetupExe()
    {
        PackageZip("Matinee-0.6.0-linux-x64.zip", withUpdater: false);

        Run();

        Assert.Empty(Directory.GetFiles(_dir, "*-setup.exe"));
        Assert.Equal($"{Files.Sha256(Path.Combine(_dir, "Matinee-0.6.0-linux-x64.zip"))}  Matinee-0.6.0-linux-x64.zip\n",
            File.ReadAllText(Path.Combine(_dir, ReleaseAssets.SumsName)));
    }

    [Fact]
    public void AWindowsPackageWithoutTheUpdaterFailsAndWritesNothing()
    {
        PackageZip("Matinee-0.6.0-win-x64.zip", withUpdater: false);

        var failure = Assert.Throws<BuildFailure>(() => Run());

        Assert.Contains("Matinee-0.6.0-win-x64.zip has no Matinee/Matinee.Updater.exe", failure.Message);
        Assert.False(File.Exists(Path.Combine(_dir, ReleaseAssets.ManifestName)));
        Assert.Empty(Directory.GetFiles(_dir, "*-setup.exe"));
    }

    [Fact]
    public void AStaleSetupExeOfAnotherVersionFails()
    {
        PackageZip("Matinee-0.6.0-win-x64.zip");
        File.WriteAllText(Path.Combine(_dir, "Matinee-0.5.0-win-x64-setup.exe"), "old");

        var failure = Assert.Throws<BuildFailure>(() => Run());

        Assert.Contains("Matinee-0.5.0-win-x64-setup.exe is not a setup of 0.6.0", failure.Message);
    }

    [Fact]
    public void ARerunReplacesTheCurrentSetupExe()
    {
        PackageZip("Matinee-0.6.0-win-x64.zip");
        Run();

        Run();

        var payload = SetupBundle.TryRead(Path.Combine(_dir, "Matinee-0.6.0-win-x64-setup.exe"));
        Assert.NotNull(payload);
        Assert.Equal(Read(ReleaseAssets.ManifestName + ".sig"), payload.Signature); // the new run's, not the first run's
        Assert.Single(Directory.GetFiles(_dir, "*-setup.exe"));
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
