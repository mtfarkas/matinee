using Matinee.Update;

namespace Matinee.App.Tests;

/// <summary>Keeps the update lock's name open until disposed, as the app does while a setup it started runs.</summary>
internal sealed class LockHolder(string installFolder) : IDisposable
{
    private readonly Mutex _mutex = new(false, UpdateLock.NameFor(installFolder));

    public void Dispose() => _mutex.Dispose();
}
