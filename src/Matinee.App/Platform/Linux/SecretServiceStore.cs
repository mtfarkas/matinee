using System.Text;
using Matinee.Core.Account;

namespace Matinee.App.Platform.Linux;

/// <summary>
/// The access token in the desktop keyring (Secret Service: GNOME Keyring, KWallet), one item with
/// <see cref="Attributes"/>. With no keyring, nothing is stored: the user stays signed in for this run and signs in
/// again next start, and <see cref="UnavailableNotice"/> says why. Never a plain-text file. Never throws.
/// Each call runs its D-Bus work on the thread pool, so a caller on the UI thread can't deadlock it.
/// </summary>
public sealed class SecretServiceStore(string? busAddress = null) : ISecretStore
{
    public const string NoKeyringNotice = "No keyring found, so Matinee can't remember your sign-in.";

    internal static readonly IReadOnlyDictionary<string, string> Attributes =
        new Dictionary<string, string> { ["application"] = "matinee", ["kind"] = "access-token" };

    private const string Label = "Matinee sign-in";
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PromptTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Where failures are written (never the token). Set by the app once its log exists.</summary>
    public Action<string>? Log { get; set; }

    public string? UnavailableNotice { get; private set; }

    public string? ReadToken() => Run("read", null, async (client, collection) =>
    {
        var (unlocked, locked) = await client.SearchItemsAsync(Attributes).WaitAsync(CallTimeout);
        if (unlocked.Length == 0 && locked.Length > 0)
        {
            var (now, prompt) = await client.UnlockAsync(locked).WaitAsync(CallTimeout);
            if (prompt != SecretServiceClient.NoObject && !await client.PromptAsync(prompt, PromptTimeout)) return null;
            unlocked = now.Length > 0 ? now : (await client.SearchItemsAsync(Attributes).WaitAsync(CallTimeout)).Unlocked;
        }
        if (unlocked.Length == 0) return null;
        var session = await client.OpenSessionAsync().WaitAsync(CallTimeout);
        var value = await client.GetSecretAsync(unlocked[0], session).WaitAsync(CallTimeout);
        return value is { Length: > 0 } ? Encoding.UTF8.GetString(value) : null;
    });

    public void WriteToken(string token) => Run("write", false, async (client, collection) =>
    {
        var session = await client.OpenSessionAsync().WaitAsync(CallTimeout);
        var (_, prompt) = await client.CreateItemAsync(collection, Label, Attributes, session, Encoding.UTF8.GetBytes(token))
            .WaitAsync(CallTimeout);
        if (prompt != SecretServiceClient.NoObject && !await client.PromptAsync(prompt, PromptTimeout))
            Log?.Invoke("the keyring didn't unlock; the sign-in isn't remembered");
        return true;
    });

    public void DeleteToken() => Run("delete", false, async (client, collection) =>
    {
        var (unlocked, locked) = await client.SearchItemsAsync(Attributes).WaitAsync(CallTimeout);
        foreach (var item in unlocked.Concat(locked))
        {
            var prompt = await client.DeleteItemAsync(item).WaitAsync(CallTimeout);
            if (prompt != SecretServiceClient.NoObject) await client.PromptAsync(prompt, PromptTimeout);
        }
        return true;
    });

    /// <summary>Connects and finds the default collection (failure: no keyring, remembered for this store), then runs
    /// <paramref name="work"/> (failure: logged, <paramref name="fallback"/> returned).</summary>
    private T Run<T>(string what, T fallback, Func<SecretServiceClient, string, Task<T>> work)
    {
        if (UnavailableNotice is not null) return fallback;
        return Task.Run(async () =>
        {
            SecretServiceClient client;
            string collection;
            try
            {
                client = await SecretServiceClient.ConnectAsync(busAddress).WaitAsync(CallTimeout);
            }
            catch (Exception e)
            {
                return Unavailable(fallback, $"no session bus or keyring ({e.GetType().Name})");
            }
            await using (client)
            {
                try
                {
                    collection = await client.ReadAliasAsync("default").WaitAsync(CallTimeout);
                }
                catch (Exception e)
                {
                    return Unavailable(fallback, $"no Secret Service on the session bus ({e.GetType().Name})");
                }
                if (collection == SecretServiceClient.NoObject) return Unavailable(fallback, "the keyring has no default collection");
                try
                {
                    return await work(client, collection);
                }
                catch (Exception e)
                {
                    Log?.Invoke($"keyring {what} failed: {e.GetType().Name}: {e.Message}");
                    return fallback;
                }
            }
        }).GetAwaiter().GetResult();
    }

    private T Unavailable<T>(T fallback, string why)
    {
        UnavailableNotice = NoKeyringNotice;
        Log?.Invoke($"sign-in can't be remembered: {why}");
        return fallback;
    }
}
