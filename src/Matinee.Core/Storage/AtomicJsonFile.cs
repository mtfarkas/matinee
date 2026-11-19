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
            return ReadStrict(path, type);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>For read-modify-write: a missing or corrupt file reads as null (start from defaults), but a file that
    /// exists and can't be read throws, so the caller doesn't overwrite what it couldn't see.</summary>
    public static T? ReadStrict<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            // Share everything, so a concurrent reader never blocks a writer's replace.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize(stream, type);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return null;
        }
    }

    public static async Task WriteAsync<T>(string path, T value, JsonTypeInfo<T> type, CancellationToken ct)
    {
        var tmp = Prepare(path);
        try
        {
            await using (var stream = File.Create(tmp))
            {
                await JsonSerializer.SerializeAsync(stream, value, type, ct).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            DeleteQuietly(tmp);
            throw;
        }
    }

    public static void Write<T>(string path, T value, JsonTypeInfo<T> type)
    {
        var tmp = Prepare(path);
        try
        {
            using (var stream = File.Create(tmp))
            {
                JsonSerializer.Serialize(stream, value, type);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            DeleteQuietly(tmp);
            throw;
        }
    }

    /// <summary>A failed write or move leaves no <c>.tmp</c> file behind.</summary>
    private static void DeleteQuietly(string tmp)
    {
        try
        {
            File.Delete(tmp);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string Prepare(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // A unique tmp name, so two writers of the same file never collide on it.
        return $"{path}.{Guid.NewGuid():N}.tmp";
    }
}
