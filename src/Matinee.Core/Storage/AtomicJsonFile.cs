using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Matinee.Core.Storage;

/// <summary>Small JSON files written atomically (tmp + flush + move), read leniently:
/// a missing, corrupt or unreadable file reads as null instead of throwing.</summary>
public static class AtomicJsonFile
{
    public static T? Read<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, type);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static async Task WriteAsync<T>(string path, T value, JsonTypeInfo<T> type, CancellationToken ct)
    {
        var tmp = Prepare(path);
        await using (var stream = File.Create(tmp))
        {
            await JsonSerializer.SerializeAsync(stream, value, type, ct).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }

    public static void Write<T>(string path, T value, JsonTypeInfo<T> type)
    {
        var tmp = Prepare(path);
        using (var stream = File.Create(tmp))
        {
            JsonSerializer.Serialize(stream, value, type);
            stream.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }

    private static string Prepare(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // A unique tmp name, so two writers of the same file never collide on it.
        return $"{path}.{Guid.NewGuid():N}.tmp";
    }
}
