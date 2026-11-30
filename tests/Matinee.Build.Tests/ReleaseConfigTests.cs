using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Matinee.Build.Tests;

/// <summary>release-please owns the version: its manifest, its config and Directory.Build.props (which sets it for
/// every project under src) must agree.</summary>
public class ReleaseConfigTests
{
    private const string VersionFile = "Directory.Build.props";

    private static JsonElement Json(string relative)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Repo.PathOf(relative)));
        return doc.RootElement.Clone();
    }

    [Fact]
    public void CsprojVersionMatchesReleaseManifest()
    {
        var csproj = File.ReadAllText(Repo.PathOf(VersionFile));
        var version = Regex.Match(csproj, "<Version>([^<]+)</Version>").Groups[1].Value.Trim();

        Assert.Equal(Json(".release-please-manifest.json").GetProperty(".").GetString(), version);
    }

    [Fact]
    public void VersionLineCarriesReleasePleaseMarker()
    {
        var line = Assert.Single(File.ReadAllLines(Repo.PathOf(VersionFile)), l => l.Contains("<Version>"));

        Assert.Contains("x-release-please-version", line);
    }

    [Fact]
    public void ConfigUpdatesTheVersionFile()
    {
        var package = Json("release-please-config.json").GetProperty("packages").GetProperty(".");
        var extraFiles = package.GetProperty("extra-files").EnumerateArray()
            .Select(f => f.ValueKind == JsonValueKind.String ? f.GetString() : f.GetProperty("path").GetString());

        Assert.Contains(VersionFile, extraFiles);
        Assert.True(package.GetProperty("bump-minor-pre-major").GetBoolean());
    }

    [Fact]
    public void ReleasePleaseJobCanLabelItsPullRequests()
    {
        // release-please finds its merged release PR by the autorelease labels; labelling needs issues: write.
        var workflow = File.ReadAllText(Repo.PathOf(".github/workflows/release-please.yml")).Replace("\r\n", "\n");
        var start = workflow.IndexOf("\n  release-please:", StringComparison.Ordinal);
        var end = workflow.IndexOf("\n  package:", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "release-please and package jobs not found");
        var job = workflow[start..end];

        Assert.Contains("contents: write", job);
        Assert.Contains("issues: write", job);
        Assert.Contains("pull-requests: write", job);
    }

    [Fact]
    public void ReleasePleaseJobStartsCiOnTheReleasePullRequest()
    {
        // The release PR's own pull_request run is held for approval (it's opened by github-actions[bot]), so it would
        // never get the ci check the main ruleset requires. A workflow_dispatch run isn't held: the job starts ci.yml on
        // the release PR's branch.
        var workflow = File.ReadAllText(Repo.PathOf(".github/workflows/release-please.yml")).Replace("\r\n", "\n");
        var start = workflow.IndexOf("\n  release-please:", StringComparison.Ordinal);
        var end = workflow.IndexOf("\n  package:", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "release-please and package jobs not found");
        var job = workflow[start..end];

        Assert.Contains("actions: write", job);
        Assert.Contains("autorelease: pending", job);
        Assert.Contains("gh workflow run ci.yml --ref", job);

        var ci = File.ReadAllText(Repo.PathOf(".github/workflows/ci.yml")).Replace("\r\n", "\n");
        var on = ci[ci.IndexOf("\non:", StringComparison.Ordinal)..ci.IndexOf("\nconcurrency:", StringComparison.Ordinal)];
        Assert.Contains("\n  workflow_dispatch:", on);
    }

    [Fact]
    public void ReleaseIsPublishedOnlyAfterItsPackagesAreAttached()
    {
        // release-please creates a draft (with its tag, so it can find its last release); the release job publishes it
        // as its last step, after the upload.
        var package = Json("release-please-config.json").GetProperty("packages").GetProperty(".");
        Assert.True(package.GetProperty("draft").GetBoolean());
        Assert.True(package.GetProperty("force-tag-creation").GetBoolean());

        var workflow = File.ReadAllText(Repo.PathOf(".github/workflows/release-please.yml")).Replace("\r\n", "\n");
        var job = workflow[workflow.IndexOf("\n  release:", StringComparison.Ordinal)..];
        var upload = job.IndexOf("gh release upload", StringComparison.Ordinal);
        var publish = job.IndexOf("--draft=false", StringComparison.Ordinal);
        Assert.True(upload >= 0, "release job does not upload the packages");
        Assert.True(publish > upload, "release job does not publish the release after uploading");
        Assert.DoesNotContain("- name:", job[publish..]);
    }

    [Fact]
    public void ReleaseUploadsTheSignedManifestAndSums()
    {
        // The signing step runs before the upload, from the secret, and every file it writes is uploaded.
        var workflow = File.ReadAllText(Repo.PathOf(".github/workflows/release-please.yml")).Replace("\r\n", "\n");
        var job = workflow[workflow.IndexOf("\n  release:", StringComparison.Ordinal)..];
        var sign = job.IndexOf("-- release-assets", StringComparison.Ordinal);
        var upload = job.IndexOf("gh release upload", StringComparison.Ordinal);
        Assert.True(sign >= 0 && upload > sign, "release job does not sign before uploading");
        Assert.Contains("RELEASE_SIGNING_KEY: ${{ secrets.RELEASE_SIGNING_KEY }}", job);

        var uploadLine = job[upload..job.IndexOf('\n', upload)];
        foreach (var file in new[] { "Matinee-*.zip", "SHA256SUMS.txt", "SHA256SUMS.txt.sig", "release.json", "release.json.sig" })
            Assert.Contains($" {file} ", uploadLine);
    }

    [Fact]
    public void CommittedSigningKeyIsAP256PublicKeyOnly()
    {
        // The key the app will trust, and that release-assets checks the secret against. Only the public half may be in
        // the repository.
        var pem = File.ReadAllText(Repo.PathOf("build/release-signing.pub.pem"));
        Assert.DoesNotContain("PRIVATE", pem, StringComparison.OrdinalIgnoreCase);
        Assert.Single(Regex.Matches(pem, "-----BEGIN "));
        Assert.Equal("PUBLIC KEY", pem[PemEncoding.Find(pem).Label]);

        using var key = ECDsa.Create();
        key.ImportFromPem(pem);
        Assert.Equal(ECCurve.NamedCurves.nistP256.Oid.Value, key.ExportParameters(includePrivateParameters: false).Curve.Oid.Value);
        Assert.ThrowsAny<CryptographicException>(() => key.ExportParameters(includePrivateParameters: true));
    }

    [Fact]
    public void PullRequestWorkflowDoesNotPackage()
    {
        // Only the release workflow produces a package; ci.yml checks.
        var workflow = File.ReadAllText(Repo.PathOf(".github/workflows/ci.yml"));

        Assert.DoesNotContain("-- publish", workflow);
        Assert.DoesNotContain("Matinee-", workflow);
    }
}
