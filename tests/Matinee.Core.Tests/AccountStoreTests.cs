using Matinee.Core.Account;

namespace Matinee.Core.Tests;

public sealed class AccountStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "matinee-tests", Guid.NewGuid().ToString("N"));
    private static readonly SavedAccount Account = new(new Uri("http://jellyfin.example.com:8096/"), "Pi", "user-1", "alex");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void DeviceIdIsStableAcrossInstances()
    {
        var first = new AccountStore(_dir).DeviceId;

        Assert.Matches("^[0-9a-f]{32}$", first);
        Assert.Equal(first, new AccountStore(_dir).DeviceId);
    }

    [Fact]
    public async Task DeviceIdSurvivesAccountDelete()
    {
        var store = new AccountStore(_dir);
        var id = store.DeviceId;
        await store.SaveAsync(Account, CancellationToken.None);

        store.Delete();

        Assert.Equal(id, new AccountStore(_dir).DeviceId);
    }

    [Fact]
    public async Task AccountRoundTripAndDelete()
    {
        var store = new AccountStore(_dir);
        Assert.Null(store.Load());

        await store.SaveAsync(Account, CancellationToken.None);
        Assert.Equal(Account, new AccountStore(_dir).Load());

        store.Delete();
        Assert.Null(new AccountStore(_dir).Load());
    }

    [Fact]
    public async Task CorruptAccountLoadsAsNull()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "account.json"), "{\"ServerUri\":");

        Assert.Null(new AccountStore(_dir).Load());
    }

    [Fact]
    public async Task AccountMissingRequiredFieldsLoadsAsNull()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "account.json"), "{\"ServerName\":\"Pi\"}");

        Assert.Null(new AccountStore(_dir).Load());
    }
}
