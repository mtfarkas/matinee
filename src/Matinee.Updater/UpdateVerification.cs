using System.Diagnostics.CodeAnalysis;
using Matinee.Update;

namespace Matinee.Updater;

/// <summary>
/// A release that passed <see cref="UpdateVerification"/>: its manifest, its package, the version it replaces (null for
/// an empty folder), and the package's zip, still open as it was checked (<see cref="PackageCheck.OpenVerified"/>), so
/// what is extracted is what was checked. Copies made with <c>with</c> share the zip; disposing one closes it.
/// </summary>
internal sealed record VerifiedUpdate(ReleaseManifest Manifest, ManifestPackage Package, AppVersion? Installed, Stream Zip) : IDisposable
{
    public void Dispose() => Zip.Dispose();
}

/// <summary>
/// The check every mode that puts files in place runs on its own, trusting nothing it was handed: the manifest's
/// signature, the package against the manifest, and the folder — a clean Matinee install older than the release, or
/// empty (a fresh install).
/// </summary>
internal static class UpdateVerification
{
    public const string Platform = "win-x64";
    public const string DidNotPass = "The update didn't pass its check.";

    /// <summary>Reads the manifest and signature files, then <see cref="TryVerify(byte[], byte[], string, string, string, out VerifiedUpdate?, out string?)"/>.</summary>
    public static bool TryVerify(string manifestPath, string signaturePath, string package, string install, string publicKeyPem,
        [NotNullWhen(true)] out VerifiedUpdate? update, [NotNullWhen(false)] out string? problem)
    {
        byte[] manifest, signature;
        try
        {
            manifest = File.ReadAllBytes(manifestPath);
            signature = File.ReadAllBytes(signaturePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            update = null;
            problem = DidNotPass;
            return false;
        }
        return TryVerify(manifest, signature, package, install, publicKeyPem, out update, out problem);
    }

    /// <summary>False with the text to show if the release can't be installed into <paramref name="install"/>. The caller disposes the result.</summary>
    public static bool TryVerify(byte[] manifestJson, byte[] signature, string package, string install, string publicKeyPem,
        [NotNullWhen(true)] out VerifiedUpdate? update, [NotNullWhen(false)] out string? problem)
    {
        update = null;
        if (!TryVerifyRelease(manifestJson, signature, package, publicKeyPem, out var release, out problem)) return false;
        if (TryCheckFolder(release, install, out update, out problem)) return true;
        release.Dispose();
        return false;
    }

    /// <summary>
    /// The release on its own, before any folder is chosen: the manifest's signature and the package against it. The
    /// result's <see cref="VerifiedUpdate.Installed"/> is null until <see cref="TryCheckFolder"/> has looked at a folder.
    /// The caller disposes the result (it holds the package open).
    /// </summary>
    public static bool TryVerifyRelease(byte[] manifestJson, byte[] signature, string package, string publicKeyPem,
        [NotNullWhen(true)] out VerifiedUpdate? release, [NotNullWhen(false)] out string? problem)
    {
        release = null;
        try
        {
            var manifest = ManifestVerifier.VerifyAndParse(manifestJson, signature, publicKeyPem);
            if (!manifest.Packages.TryGetValue(Platform, out var expected))
            {
                problem = DidNotPass;
                return false;
            }
            release = new VerifiedUpdate(manifest, expected, null, PackageCheck.OpenVerified(package, expected));
            problem = null;
            return true;
        }
        catch (UpdateCheckException)
        {
            problem = DidNotPass;
            return false;
        }
    }

    /// <summary>A verified release against the folder it would go into: empty or missing, or a clean Matinee install older than the release.</summary>
    public static bool TryCheckFolder(VerifiedUpdate release, string install,
        [NotNullWhen(true)] out VerifiedUpdate? update, [NotNullWhen(false)] out string? problem)
    {
        update = null;
        var version = release.Manifest.Version;
        AppVersion? installed = null;
        if (!InstallFolder.IsEmptyOrMissing(install))
        {
            var list = InstallFolder.Inspect(install) == FolderKind.Matinee ? InstallFolder.ReadList(install) : null;
            if (list is null)
            {
                problem = $"Matinee {version} is available. Move Matinee into a folder of its own to update it.";
                return false;
            }
            // Strictly older: an old, validly signed release replayed at us must not downgrade the install.
            if (list.Version >= version)
            {
                problem = $"Matinee {list.Version} is already installed, so Matinee {version} wasn't installed.";
                return false;
            }
            installed = list.Version;
        }

        update = release with { Installed = installed };
        problem = null;
        return true;
    }
}
