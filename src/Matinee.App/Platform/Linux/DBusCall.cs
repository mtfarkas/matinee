using Tmds.DBus.Protocol;

namespace Matinee.App.Platform.Linux;

/// <summary>Writes a method call's arguments (the writer is a ref struct, so it's passed by reference).</summary>
internal delegate void DBusArgs(ref MessageWriter writer);

/// <summary>One D-Bus method call over the low-level API (no reflection, AOT-safe).</summary>
internal static class DBusCall
{
    public static Task<T> CallAsync<T>(DBusConnection connection, string destination, string path, string @interface,
        string member, string? signature, DBusArgs? args, MessageValueReader<T> read)
    {
        var writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(destination, path, @interface, member, signature, MessageFlags.None);
            args?.Invoke(ref writer);
            return connection.CallMethodAsync(writer.CreateMessage(), read);
        }
        finally
        {
            writer.Dispose();
        }
    }

    /// <summary>Connects to <paramref name="busAddress"/>, or the session bus when null.</summary>
    public static async Task<DBusConnection> ConnectAsync(string? busAddress)
    {
        var address = busAddress ?? DBusAddress.Session ?? throw new InvalidOperationException("No session bus address.");
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
