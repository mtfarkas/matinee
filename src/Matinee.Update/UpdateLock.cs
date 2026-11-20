using System.Security.Cryptography;
using System.Text;

namespace Matinee.Update;

/// <summary>
/// The per-install-folder lock that lets one update run at a time: a named mutex. The updater takes it in update mode
/// and holds it until it is done (the elevated helper's run included), so a second updater for the folder exits, and
/// the app refuses to stage or hand off while any process has it open. A mutex belongs to the thread that took it:
/// take and dispose it on the same thread.
/// </summary>
public sealed class UpdateLock : IDisposable
{
    private readonly Mutex _mutex;

    private UpdateLock(Mutex mutex) => _mutex = mutex;

    /// <summary><c>Local\Matinee.Update.&lt;16 hex&gt;</c>, from the SHA-256 of the lower-cased full path.</summary>
    public static string NameFor(string installFolder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installFolder)).ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(full));
        return @"Local\Matinee.Update." + Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }

    /// <summary>Takes the lock on the calling thread. Null when another holder has it, or it can't be opened (another session's).</summary>
    public static UpdateLock? TryTake(string installFolder)
    {
        Mutex? mutex = null;
        try
        {
            mutex = new Mutex(false, NameFor(installFolder));
            bool owned;
            try
            {
                owned = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                // An updater that died holding it: the lock is ours now.
                owned = true;
            }
            if (owned) return new UpdateLock(mutex);
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
        }
        mutex?.Dispose();
        return null;
    }

    /// <summary>
    /// True while any process has the lock open: an updater running for the folder, or an app handing off to one.
    /// A lock that exists but can't be opened counts as held.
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

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
