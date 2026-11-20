using Matinee.Update;

namespace Matinee.Update.Tests;

public sealed class UpdateLockTests
{
    private readonly string _install = Path.Combine(Path.GetTempPath(), "matinee-ul-" + Guid.NewGuid().ToString("N"), "Matinee");

    [Fact]
    public void NameIs16HexOfTheLowerCasedFullPath()
    {
        var name = UpdateLock.NameFor(_install);

        Assert.Matches(@"^Local\\Matinee\.Update\.[0-9a-f]{16}$", name);
        Assert.Equal(name, UpdateLock.NameFor(_install.ToUpperInvariant() + Path.DirectorySeparatorChar));
        Assert.NotEqual(name, UpdateLock.NameFor(Path.Combine(Path.GetDirectoryName(_install)!, "Other")));
    }

    [Fact]
    public void NobodyHoldsItUntilItIsTaken()
    {
        Assert.False(UpdateLock.IsHeld(_install));
    }

    [Fact]
    public void WhileOneHolderHasItNoOtherCanTakeIt()
    {
        using var holder = new LockHolder(_install);

        Assert.True(UpdateLock.IsHeld(_install));
        Assert.Null(UpdateLock.TryTake(_install));
        Assert.False(UpdateLock.IsHeld(_install + "-other"));
    }

    [Fact]
    public void OnceReleasedItCanBeTakenAgain()
    {
        new LockHolder(_install).Dispose();

        Assert.False(UpdateLock.IsHeld(_install));
        using var again = UpdateLock.TryTake(_install);
        Assert.NotNull(again);
    }
}

/// <summary>Takes the update lock on a thread of its own (a mutex belongs to the thread that took it) and holds it until disposed.</summary>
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
