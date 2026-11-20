using System.Buffers.Binary;
using System.Text;

namespace Matinee.Update;

/// <summary>What <see cref="SetupBundle.TryRead"/> finds in a setup exe: the signed manifest and where the package zip sits.</summary>
public sealed record SetupPayload(byte[] Manifest, byte[] Signature, long ZipOffset, long ZipLength)
{
    /// <summary>Copies the embedded zip out of the setup exe, streaming.</summary>
    public void ExtractZip(string exePath, string destination)
    {
        using var source = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        source.Seek(ZipOffset, SeekOrigin.Begin);
        using var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        var remaining = ZipLength;
        while (remaining > 0)
        {
            var read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read == 0) throw new EndOfStreamException("The setup file is shorter than it says.");
            target.Write(buffer, 0, read);
            remaining -= read;
        }
    }
}

/// <summary>
/// The setup exe format: <c>[updater exe][zip][release.json][release.json.sig][trailer]</c>. The trailer is the zip,
/// manifest and signature lengths (3 little-endian <c>long</c> values) followed by the 8-byte magic <c>MTNSETUP</c>.
/// </summary>
public static class SetupBundle
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MTNSETUP");
    private const int TrailerSize = 3 * sizeof(long) + 8;

    public static void Write(string updaterExe, string zip, byte[] manifest, byte[] signature, string output)
    {
        using var target = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var exe = File.OpenRead(updaterExe)) exe.CopyTo(target);
        long zipLength;
        using (var zipStream = File.OpenRead(zip))
        {
            zipLength = zipStream.Length;
            zipStream.CopyTo(target);
        }
        target.Write(manifest);
        target.Write(signature);

        Span<byte> trailer = stackalloc byte[TrailerSize];
        BinaryPrimitives.WriteInt64LittleEndian(trailer, zipLength);
        BinaryPrimitives.WriteInt64LittleEndian(trailer[8..], manifest.Length);
        BinaryPrimitives.WriteInt64LittleEndian(trailer[16..], signature.Length);
        Magic.CopyTo(trailer[24..]);
        target.Write(trailer);
    }

    /// <summary>Reads the payload of a setup exe, or null if <paramref name="exePath"/> carries none or a damaged one. A bad trailer never throws.</summary>
    public static SetupPayload? TryRead(string exePath)
    {
        try
        {
            using var file = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length < TrailerSize) return null;

            var trailer = new byte[TrailerSize];
            file.Seek(-TrailerSize, SeekOrigin.End);
            file.ReadExactly(trailer);
            if (!trailer.AsSpan(24).SequenceEqual(Magic)) return null;

            var zipLength = BinaryPrimitives.ReadInt64LittleEndian(trailer);
            var manifestLength = BinaryPrimitives.ReadInt64LittleEndian(trailer.AsSpan(8));
            var signatureLength = BinaryPrimitives.ReadInt64LittleEndian(trailer.AsSpan(16));
            if (zipLength < 0 || manifestLength < 0 || signatureLength < 0) return null;

            // Compare without summing, so huge lengths can't overflow.
            var space = file.Length - TrailerSize;
            if (zipLength > space || manifestLength > space - zipLength
                || signatureLength > space - zipLength - manifestLength) return null;
            if (manifestLength > int.MaxValue || signatureLength > int.MaxValue) return null;

            var zipOffset = space - signatureLength - manifestLength - zipLength;
            var manifest = new byte[manifestLength];
            var signature = new byte[signatureLength];
            file.Seek(zipOffset + zipLength, SeekOrigin.Begin);
            file.ReadExactly(manifest);
            file.ReadExactly(signature);
            return new SetupPayload(manifest, signature, zipOffset, zipLength);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
