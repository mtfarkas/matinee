using Tmds.DBus.Protocol;

namespace Matinee.App.Platform.Linux;

/// <summary>
/// The calls Matinee makes to the freedesktop Secret Service (GNOME Keyring, KWallet), over the low-level D-Bus API
/// (no reflection, so AOT-safe). Secrets travel in the "plain" session: the bus is local to the user's session, as with
/// libsecret's default. One connection per client.
/// </summary>
internal sealed class SecretServiceClient : IAsyncDisposable
{
    private const string Service = "org.freedesktop.secrets";
    private const string ServicePath = "/org/freedesktop/secrets";
    private const string ServiceInterface = "org.freedesktop.Secret.Service";
    private const string CollectionInterface = "org.freedesktop.Secret.Collection";
    private const string ItemInterface = "org.freedesktop.Secret.Item";
    private const string PromptInterface = "org.freedesktop.Secret.Prompt";

    /// <summary>"No prompt needed" / "no such object" in the Secret Service API.</summary>
    public const string NoObject = "/";

    private readonly DBusConnection _connection;

    private SecretServiceClient(DBusConnection connection) => _connection = connection;

    /// <summary>Connects to <paramref name="busAddress"/>, or the session bus when null.</summary>
    public static async Task<SecretServiceClient> ConnectAsync(string? busAddress)
    {
        var address = busAddress ?? DBusAddress.Session ?? throw new DBusConnectionException("No session bus address.", null!);
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            return new SecretServiceClient(connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public ValueTask DisposeAsync()
    {
        _connection.Dispose();
        return ValueTask.CompletedTask;
    }

    private delegate void ArgsWriter(ref MessageWriter writer);

    private Task<T> CallAsync<T>(string path, string @interface, string member, string? signature, ArgsWriter? args,
        MessageValueReader<T> read)
    {
        var writer = _connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, path, @interface, member, signature, MessageFlags.None);
            args?.Invoke(ref writer);
            return _connection.CallMethodAsync(writer.CreateMessage(), read);
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static string[] Paths(ObjectPath[] paths) => [.. paths.Select(p => p.ToString())];

    private static void WritePaths(ref MessageWriter writer, IReadOnlyList<string> paths)
    {
        var start = writer.WriteArrayStart(DBusType.ObjectPath);
        foreach (var path in paths) writer.WriteObjectPath(path);
        writer.WriteArrayEnd(start);
    }

    private static void WriteStringDict(ref MessageWriter writer, IReadOnlyDictionary<string, string> values)
    {
        var start = writer.WriteDictionaryStart();
        foreach (var (key, value) in values)
        {
            writer.WriteDictionaryEntryStart();
            writer.WriteString(key);
            writer.WriteString(value);
        }
        writer.WriteDictionaryEnd(start);
    }

    /// <summary>A "plain" session; returns its object path.</summary>
    public Task<string> OpenSessionAsync() =>
        CallAsync(ServicePath, ServiceInterface, "OpenSession", "sv",
            (ref MessageWriter w) =>
            {
                w.WriteString("plain");
                w.WriteVariantString("");
            },
            (m, _) =>
            {
                var r = m.GetBodyReader();
                r.ReadVariantValue();
                return r.ReadObjectPath().ToString();
            });

    /// <summary>The collection behind an alias ("default"), or <see cref="NoObject"/> when there is none.</summary>
    public Task<string> ReadAliasAsync(string name) =>
        CallAsync(ServicePath, ServiceInterface, "ReadAlias", "s", (ref MessageWriter w) => w.WriteString(name),
            (m, _) => m.GetBodyReader().ReadObjectPath().ToString());

    public Task<(string[] Unlocked, string[] Locked)> SearchItemsAsync(IReadOnlyDictionary<string, string> attributes) =>
        CallAsync(ServicePath, ServiceInterface, "SearchItems", "a{ss}",
            (ref MessageWriter w) => WriteStringDict(ref w, attributes),
            (m, _) =>
            {
                var r = m.GetBodyReader();
                return (Paths(r.ReadArrayOfObjectPath()), Paths(r.ReadArrayOfObjectPath()));
            });

    public Task<(string[] Unlocked, string Prompt)> UnlockAsync(IReadOnlyList<string> objects) =>
        CallAsync(ServicePath, ServiceInterface, "Unlock", "ao", (ref MessageWriter w) => WritePaths(ref w, objects),
            (m, _) =>
            {
                var r = m.GetBodyReader();
                return (Paths(r.ReadArrayOfObjectPath()), r.ReadObjectPath().ToString());
            });

    /// <summary>For tests: locks collections or items.</summary>
    public Task<(string[] Locked, string Prompt)> LockAsync(IReadOnlyList<string> objects) =>
        CallAsync(ServicePath, ServiceInterface, "Lock", "ao", (ref MessageWriter w) => WritePaths(ref w, objects),
            (m, _) =>
            {
                var r = m.GetBodyReader();
                return (Paths(r.ReadArrayOfObjectPath()), r.ReadObjectPath().ToString());
            });

    /// <summary>The secret's value of an unlocked item, or null when the service returned none for it.</summary>
    public Task<byte[]?> GetSecretAsync(string item, string session) =>
        CallAsync(ServicePath, ServiceInterface, "GetSecrets", "ao" + "o",
            (ref MessageWriter w) =>
            {
                WritePaths(ref w, [item]);
                w.WriteObjectPath(session);
            },
            (m, _) =>
            {
                var r = m.GetBodyReader();
                var end = r.ReadDictionaryStart();
                while (r.HasNext(end))
                {
                    var path = r.ReadObjectPath().ToString();
                    r.AlignStruct();
                    r.ReadObjectPath(); // session
                    r.ReadArrayOfByte(); // parameters (none for "plain")
                    var value = r.ReadArrayOfByte();
                    r.ReadString(); // content type
                    if (path == item) return value;
                }
                return null;
            });

    /// <summary>Creates (or, with the same attributes, replaces) an item in <paramref name="collection"/>.</summary>
    public Task<(string Item, string Prompt)> CreateItemAsync(string collection, string label,
        IReadOnlyDictionary<string, string> attributes, string session, byte[] value) =>
        CallAsync(collection, CollectionInterface, "CreateItem", "a{sv}(oayays)b",
            (ref MessageWriter w) =>
            {
                var props = w.WriteDictionaryStart();
                w.WriteDictionaryEntryStart();
                w.WriteString("org.freedesktop.Secret.Item.Label");
                w.WriteVariantString(label);
                w.WriteDictionaryEntryStart();
                w.WriteString("org.freedesktop.Secret.Item.Attributes");
                w.WriteVariant(new Dict<string, string>(attributes.ToDictionary()).AsVariantValue());
                w.WriteDictionaryEnd(props);
                w.WriteStructureStart();
                w.WriteObjectPath(session);
                w.WriteArray(Array.Empty<byte>());
                w.WriteArray(value);
                w.WriteString("text/plain");
                w.WriteBool(true);
            },
            (m, _) =>
            {
                var r = m.GetBodyReader();
                return (r.ReadObjectPath().ToString(), r.ReadObjectPath().ToString());
            });

    /// <summary>Deletes an item; returns a prompt path (or <see cref="NoObject"/>).</summary>
    public Task<string> DeleteItemAsync(string item) =>
        CallAsync(item, ItemInterface, "Delete", null, null, (m, _) => m.GetBodyReader().ReadObjectPath().ToString());

    /// <summary>Shows a prompt (an unlock dialog) and waits for it. False when it was dismissed, failed or timed out.</summary>
    public async Task<bool> PromptAsync(string prompt, TimeSpan timeout)
    {
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await _connection.WatchSignalAsync(null!, prompt, PromptInterface, "Completed",
            (m, _) => m.GetBodyReader().ReadBool(),
            (Notification<bool> n) => completed.TrySetResult(n.HasValue && !n.Value), // Completed(dismissed, result)
            null, ObserverFlags.None, null);
        await CallAsync(prompt, PromptInterface, "Prompt", "s", (ref MessageWriter w) => w.WriteString(""),
            (_, _) => true);
        try
        {
            return await completed.Task.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
