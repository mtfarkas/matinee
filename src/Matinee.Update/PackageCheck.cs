using System.IO.Compression;
using System.Security.Cryptography;

namespace Matinee.Update;

/// <summary>Checks a downloaded package against the size and hash the signed manifest promised.</summary>
public static class PackageCheck
{
    /// <summary>Throws <see cref="UpdateCheckException"/> ("package") unless the file has exactly the expected size and SHA-256.</summary>
    public static void Verify(string zipPath, ManifestPackage expected)
    {
        using var stream = OpenVerified(zipPath, expected);
    }

    /// <summary>
    /// Opens the package once and checks it, returning the open stream (at its start), so the bytes used are the bytes
    /// checked. It is opened with <see cref="FileShare.Read"/>: on Windows nobody
    /// can write, replace, rename or delete it while it is held, and a writer that already has it makes the open fail.
    /// Throws <see cref="UpdateCheckException"/> ("package") if it can't be opened or doesn't match.
    /// </summary>
    public static FileStream OpenVerified(string zipPath, ManifestPackage expected)
    {
        FileStream? stream = null;
        try
        {
            stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Verify(stream, expected);
            stream.Position = 0;
            return stream;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or UpdateCheckException)
        {
            stream?.Dispose();
            throw e as UpdateCheckException ?? new UpdateCheckException("package");
        }
    }

    /// <summary>Hashes the stream from its current position to its end.</summary>
    private static void Verify(Stream stream, ManifestPackage expected)
    {
        if (stream.Length - stream.Position != expected.Size) throw new UpdateCheckException("package");
        var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        if (!string.Equals(actual, expected.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new UpdateCheckException("package");
    }
}
