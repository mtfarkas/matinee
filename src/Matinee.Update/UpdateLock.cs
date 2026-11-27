using System.Security.Cryptography;
using System.Text;

namespace Matinee.Update;

/// <summary>
/// The per-install-folder lock that lets one update setup run at a time: a named mutex that the app creating a setup
/// keeps open while that setup runs (its handle goes when the setup exits, or when that app does). While the name
/// exists the app refuses to download over, or start, another setup for the folder.
/// </summary>
public static class UpdateLock
{
    /// <summary><c>Local\Matinee.Update.&lt;16 hex&gt;</c>, from the SHA-256 of the lower-cased full path.</summary>
    public static string NameFor(string installFolder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installFolder)).ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(full));
        return @"Local\Matinee.Update." + Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }

    /// <summary>
    /// True while any process has the lock open: an app with a setup running for the folder. A lock that exists but
    /// can't be opened (another session's, an elevated one's) counts as held.
    /// </summary>
    public static bool IsHeld(string installFolder)
    {
        try
        {
            if (!Mutex.TryOpenExisting(NameFor(installFolder), out var existing)) return false;
            existing.Dispose();
            return true;
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }
}
