using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Matinee.Core.Account;

namespace Matinee.App.Platform.Windows;

/// <summary>The access token in <c>token.bin</c>, encrypted with DPAPI for the current Windows user. A file that can't
/// be read or decrypted (corrupt, copied from another user or machine) reads as signed out.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretStore(string dataDirectory) : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Matinee.v1");

    private string FilePath => Path.Combine(dataDirectory, "token.bin");

    public string? ReadToken()
    {
        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
            return plain.Length > 0 ? Encoding.UTF8.GetString(plain) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    public void WriteToken(string token)
    {
        Directory.CreateDirectory(dataDirectory);
        var cipher = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser);
        var tmp = FilePath + ".tmp";
        File.WriteAllBytes(tmp, cipher);
        File.Move(tmp, FilePath, overwrite: true);
    }

    public void DeleteToken()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
