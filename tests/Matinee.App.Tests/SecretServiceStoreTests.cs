using System.Diagnostics;
using Matinee.App.Platform.Linux;

namespace Matinee.App.Tests;

/// <summary>Against the real Secret Service on the session bus (CI and local runs use build/ci/linux-test-session.sh,
/// which starts an unlocked GNOME Keyring). Each test removes its item.</summary>
public sealed class SecretServiceStoreTests : IDisposable
{
    public void Dispose()
    {
        if (SecretServiceFactAttribute.Available) new SecretServiceStore().DeleteToken();
    }

    [SecretServiceFact]
    public void RoundTrip()
    {
        new SecretServiceStore().WriteToken("tok-1");

        Assert.Equal("tok-1", new SecretServiceStore().ReadToken());
    }

    [SecretServiceFact]
    public async Task WriteReplaces()
    {
        var store = new SecretServiceStore();
        store.WriteToken("a");
        store.WriteToken("b");

        Assert.Equal("b", new SecretServiceStore().ReadToken());
        await using var client = await SecretServiceClient.ConnectAsync(null);
        var (unlocked, locked) = await client.SearchItemsAsync(SecretServiceStore.Attributes);
        Assert.Single(unlocked.Concat(locked));
    }

    [SecretServiceFact]
    public void DeleteThenReadIsNull()
    {
        var store = new SecretServiceStore();
        store.WriteToken("gone");
        store.DeleteToken();

        Assert.Null(new SecretServiceStore().ReadToken());
    }

    [SecretServiceFact]
    public async Task LockedKeyringDoesNotThrow()
    {
        var password = Environment.GetEnvironmentVariable("MATINEE_TEST_KEYRING_PASSWORD");
        Assert.SkipWhen(password is null, "needs build/ci/linux-test-session.sh (its keyring password unlocks the keyring again)");
        new SecretServiceStore().WriteToken("locked-tok");
        await using (var client = await SecretServiceClient.ConnectAsync(null))
            await client.LockAsync([await client.ReadAliasAsync("default")]);
        try
        {
            var watch = Stopwatch.StartNew();
            var token = new SecretServiceStore().ReadToken(); // the unlock prompt can't show here: dismissed, or unlocks

            Assert.True(token is null or "locked-tok");
            Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(65));
        }
        finally
        {
            await KeyringTestHelper.UnlockDefaultAsync(password!); // as it was, for the tests that run after this one
        }
    }

    [LinuxFact]
    public void NoBusIsUnavailable()
    {
        var store = new SecretServiceStore("unix:path=/nonexistent/matinee-bus");

        Assert.Null(store.ReadToken());
        store.WriteToken("x");
        store.DeleteToken();
        Assert.Equal(SecretServiceStore.NoKeyringNotice, store.UnavailableNotice);
    }
}
