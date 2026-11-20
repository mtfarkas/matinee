using System.Diagnostics.CodeAnalysis;
using Matinee.Update;

namespace Matinee.Updater;

/// <summary>A release that passed <see cref="UpdateVerification"/>: its manifest, its package, and the version it replaces (null for an empty folder).</summary>
internal sealed record VerifiedUpdate(ReleaseManifest Manifest, ManifestPackage Package, AppVersion? Installed);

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

    /// <summary>False with the text to show if the release can't be installed into <paramref name="install"/>.</summary>
    public static bool TryVerify(byte[] manifestJson, byte[] signature, string package, string install, string publicKeyPem,
        [NotNullWhen(true)] out VerifiedUpdate? update, [NotNullWhen(false)] out string? problem)
    {
        update = null;
        ReleaseManifest manifest;
        ManifestPackage? expected;
        try
        {
            manifest = ManifestVerifier.VerifyAndParse(manifestJson, signature, publicKeyPem);
            if (!manifest.Packages.TryGetValue(Platform, out expected))
            {
                problem = DidNotPass;
                return false;
            }
            PackageCheck.Verify(package, expected);
        }
        catch (UpdateCheckException)
        {
            problem = DidNotPass;
            return false;
        }

        AppVersion? installed = null;
        if (!InstallFolder.IsEmptyOrMissing(install))
        {
            var list = InstallFolder.Inspect(install) == FolderKind.Matinee ? InstallFolder.ReadList(install) : null;
            if (list is null)
            {
                problem = $"Matinee {manifest.Version} is available. Move Matinee into a folder of its own to update it.";
                return false;
            }
            // Strictly older: an old, validly signed release replayed at us must not downgrade the install.
            if (list.Version >= manifest.Version)
            {
                problem = $"Matinee {list.Version} is already installed, so Matinee {manifest.Version} wasn't installed.";
                return false;
            }
            installed = list.Version;
        }

        update = new VerifiedUpdate(manifest, expected, installed);
        problem = null;
        return true;
    }
}
