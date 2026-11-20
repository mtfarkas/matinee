using System.Security.Cryptography;

namespace Matinee.Update;

/// <summary>
/// Checks a release manifest against its detached signature: ECDSA P-256 over SHA-256, DER-encoded, exactly as the
/// release job writes it. The signature is checked before the manifest is parsed.
/// </summary>
public static class ManifestVerifier
{
    public static ReleaseManifest VerifyAndParse(byte[] json, byte[] signature, string publicKeyPem)
    {
        bool valid;
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            valid = key.VerifyData(json, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            valid = false;
        }

        if (!valid) throw new UpdateCheckException("signature");
        return ReleaseManifest.Parse(json);
    }
}
