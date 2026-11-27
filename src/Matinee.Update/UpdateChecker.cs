namespace Matinee.Update;

/// <summary>The outcome of an update check.</summary>
public abstract record CheckResult
{
    /// <summary>Nothing newer to install for this platform. <paramref name="Latest"/> is the version to show as current.</summary>
    public sealed record UpToDate(AppVersion Latest) : CheckResult;

    /// <summary>A newer, signed release with a package for this platform.</summary>
    public sealed record Available(ReleaseManifest Manifest, ManifestPackage Package, byte[] ManifestBytes, byte[] Signature) : CheckResult;

    /// <summary>The check could not be completed or trusted; never to be shown as up to date.</summary>
    public sealed record Failed(string Reason) : CheckResult;
}

/// <summary>Reads and verifies the signed manifest and says whether a newer release exists for this platform.</summary>
public sealed class UpdateChecker(IUpdateSource source, string publicKeyPem)
{
    public const string ManifestName = "release.json";
    public const string SignatureName = "release.json.sig";
    private const long MaxManifestBytes = 64 * 1024;
    private const long MaxSignatureBytes = 1024;

    public async Task<CheckResult> CheckAsync(AppVersion current, string platform, CancellationToken ct)
    {
        try
        {
            var json = await source.ReadAsync(ManifestName, MaxManifestBytes, ct).ConfigureAwait(false);
            var signature = await source.ReadAsync(SignatureName, MaxSignatureBytes, ct).ConfigureAwait(false);
            var manifest = ManifestVerifier.VerifyAndParse(json, signature, publicKeyPem);

            // Never offer a downgrade, and a release without a package (or setup exe) for this platform is not an update for it.
            if (manifest.Version.CompareTo(current) <= 0 || !manifest.Packages.TryGetValue(platform, out var package)
                || package.Installer is null)
                return new CheckResult.UpToDate(current);
            return new CheckResult.Available(manifest, package, json, signature);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (UpdateCheckException e)
        {
            return new CheckResult.Failed(e.Message);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            return new CheckResult.Failed(e.Message);
        }
    }
}
