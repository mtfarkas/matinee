using System.Runtime.Versioning;
using System.Text;
using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

[SupportedOSPlatform("windows")]
[Trait("Job", "Windows")]
public sealed class DpapiSecretStoreTests : IDisposable
{
    private readonly TempDir _dir = new();
    private string TokenFile => Path.Combine(_dir.Path, "token.bin");

    public void Dispose() => _dir.Dispose();

    [WindowsFact("DPAPI")]
    public void DpapiRoundTrip()
    {
        new DpapiSecretStore(_dir.Path).WriteToken("tok-abc-123");

        Assert.Equal("tok-abc-123", new DpapiSecretStore(_dir.Path).ReadToken());
    }

    [WindowsFact("DPAPI")]
    public void MissingTokenReadsAsNull() => Assert.Null(new DpapiSecretStore(_dir.Path).ReadToken());

    [WindowsFact("DPAPI")]
    public void DpapiCorruptFileReadsAsNull()
    {
        File.WriteAllBytes(TokenFile, [1, 2, 3, 4]);

        Assert.Null(new DpapiSecretStore(_dir.Path).ReadToken());
    }

    [WindowsFact("DPAPI")]
    public void DpapiFileIsNotPlaintext()
    {
        new DpapiSecretStore(_dir.Path).WriteToken("tok-abc-123");

        var bytes = File.ReadAllBytes(TokenFile);
        Assert.DoesNotContain("tok-abc-123", Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain("tok-abc-123", Encoding.Unicode.GetString(bytes));
    }

    [WindowsFact("DPAPI")]
    public void DeleteRemovesToken()
    {
        var store = new DpapiSecretStore(_dir.Path);
        store.WriteToken("tok");

        store.DeleteToken();
        store.DeleteToken(); // idempotent

        Assert.Null(store.ReadToken());
    }
}
