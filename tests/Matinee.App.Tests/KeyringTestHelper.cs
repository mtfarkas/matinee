using Tmds.DBus.Protocol;

namespace Matinee.App.Tests;

/// <summary>Unlocks GNOME Keyring's default collection with its password, without a prompt (gnome-keyring's own
/// internal interface), so a test that locked it can leave the keyring as it found it.</summary>
internal static class KeyringTestHelper
{
    private const string Service = "org.freedesktop.secrets";

    public static async Task UnlockDefaultAsync(string password)
    {
        using var connection = new DBusConnection(DBusAddress.Session!);
        await connection.ConnectAsync();
        var collection = await CallAsync(connection, "/org/freedesktop/secrets", "org.freedesktop.Secret.Service", "ReadAlias", "s",
            (ref MessageWriter w) => w.WriteString("default"), (m, _) => m.GetBodyReader().ReadObjectPath().ToString());
        var session = await CallAsync(connection, "/org/freedesktop/secrets", "org.freedesktop.Secret.Service", "OpenSession", "sv",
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
        await CallAsync(connection, "/org/freedesktop/secrets", "org.gnome.keyring.InternalUnsupportedGuiltRiddenInterface",
            "UnlockWithMasterPassword", "o(oayays)",
            (ref MessageWriter w) =>
            {
                w.WriteObjectPath(collection);
                w.WriteStructureStart();
                w.WriteObjectPath(session);
                w.WriteArray(Array.Empty<byte>());
                w.WriteArray(System.Text.Encoding.UTF8.GetBytes(password));
                w.WriteString("text/plain");
            },
            (_, _) => true);
    }

    private delegate void ArgsWriter(ref MessageWriter writer);

    private static Task<T> CallAsync<T>(DBusConnection connection, string path, string @interface, string member,
        string signature, ArgsWriter args, MessageValueReader<T> read)
    {
        var writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, path, @interface, member, signature, MessageFlags.None);
            args(ref writer);
            return connection.CallMethodAsync(writer.CreateMessage(), read);
        }
        finally
        {
            writer.Dispose();
        }
    }
}
