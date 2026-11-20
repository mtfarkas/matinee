using System.Buffers.Binary;
using System.Text;

namespace Matinee.Update.Tests;

public class SetupBundleTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("matinee-bundle").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string Make(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void BundleRoundTrips()
    {
        var exe = Make("updater.exe", Encoding.ASCII.GetBytes("MZ fake updater exe"));
        var zipBytes = new byte[100_000];
        new Random(7).NextBytes(zipBytes);
        var zip = Make("pkg.zip", zipBytes);
        var manifest = Encoding.UTF8.GetBytes("{\"schema\":1}");
        var signature = new byte[] { 1, 2, 3, 4, 5 };
        var output = Path.Combine(_dir, "setup.exe");

        SetupBundle.Write(exe, zip, manifest, signature, output);
        var payload = SetupBundle.TryRead(output);

        Assert.NotNull(payload);
        Assert.Equal(manifest, payload.Manifest);
        Assert.Equal(signature, payload.Signature);
        Assert.Equal(zipBytes.Length, payload.ZipLength);
        var extracted = Path.Combine(_dir, "out.zip");
        payload.ExtractZip(output, extracted);
        Assert.Equal(zipBytes, File.ReadAllBytes(extracted));
        // the exe itself is still at the front
        Assert.StartsWith("MZ fake", Encoding.ASCII.GetString(File.ReadAllBytes(output), 0, 20));
    }

    [Fact]
    public void PlainExeHasNoPayload()
    {
        var exe = Make("plain.exe", new byte[5000]);
        Assert.Null(SetupBundle.TryRead(exe));
    }

    [Fact]
    public void TruncatedTrailerHasNoPayload()
    {
        var exe = Make("tiny.exe", new byte[10]);
        Assert.Null(SetupBundle.TryRead(exe));
    }

    [Fact]
    public void LengthsBeyondTheFileHaveNoPayload()
    {
        var bytes = new byte[100 + 32];
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(100), 1_000_000);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(108), 1);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(116), 1);
        Encoding.ASCII.GetBytes("MTNSETUP").CopyTo(bytes, 124);
        Assert.Null(SetupBundle.TryRead(Make("big.exe", bytes)));
    }

    [Fact]
    public void NegativeLengthsHaveNoPayload()
    {
        var bytes = new byte[100 + 32];
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(100), 50);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(108), -10);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(116), 60);
        Encoding.ASCII.GetBytes("MTNSETUP").CopyTo(bytes, 124);
        Assert.Null(SetupBundle.TryRead(Make("neg.exe", bytes)));
    }
}
