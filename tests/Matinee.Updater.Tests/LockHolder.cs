using Matinee.Update;

namespace Matinee.Updater.Tests;

/// <summary>Takes the update lock on a thread of its own (a mutex belongs to the thread that took it) and holds it until disposed: another updater.</summary>
internal sealed class LockHolder : IDisposable
{
    private readonly ManualResetEventSlim _taken = new();
    private readonly ManualResetEventSlim _release = new();
    private readonly Thread _thread;

    public LockHolder(string installFolder)
    {
        _thread = new Thread(() =>
        {
            using var held = UpdateLock.TryTake(installFolder) ?? throw new InvalidOperationException("Not taken.");
            _taken.Set();
            _release.Wait();
        });
        _thread.Start();
        if (!_taken.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("The lock wasn't taken.");
    }

    public void Dispose()
    {
        _release.Set();
        _thread.Join();
        _taken.Dispose();
        _release.Dispose();
    }
}
