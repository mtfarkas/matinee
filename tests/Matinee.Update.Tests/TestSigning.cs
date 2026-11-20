using System.Security.Cryptography;
using System.Text;

namespace Matinee.Update.Tests;

internal static class TestSigning
{
    public const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public static string Manifest(string version, bool withWinPackage = true)
    {
        var packages = withWinPackage
            ? $"\"win-x64\":{{\"file\":\"Matinee-{version}-win-x64.zip\",\"size\":1234,\"sha256\":\"{Sha}\"}}"
            : "";
        return $"{{\"schema\":1,\"version\":\"{version}\",\"tag\":\"v{version}\",\"packages\":{{{packages}}}}}";
    }

    public static (byte[] Json, byte[] Signature, string PublicPem) Sign(string manifest)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var json = Encoding.UTF8.GetBytes(manifest);
        var signature = key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        return (json, signature, key.ExportSubjectPublicKeyInfoPem());
    }
}
