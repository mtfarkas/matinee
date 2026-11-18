using Matinee.App.Images;

namespace Matinee.App.Tests;

public class DisplayTrackedCacheTests
{
    private sealed class Pixels(long size) : IDisposable
    {
        public long Size { get; } = size;
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    private static DisplayTrackedCache<string, Pixels> Cache(long budget = 100) => new(budget, p => p.Size);

    [Fact]
    public void EvictedUndisplayedValueIsDisposedImmediately()
    {
        var cache = Cache();
        var a = new Pixels(60);
        cache.Add("a", a);

        cache.Add("b", new Pixels(60)); // evicts a; nothing displays it

        Assert.True(a.Disposed);
    }

    [Fact]
    public void EvictedValueStillDisplayedIsNotDisposedUntilReleased()
    {
        var cache = Cache();
        var a = new Pixels(60);
        cache.Add("a", a);
        Assert.True(cache.TryAcquire("a", out var shown));

        cache.Add("b", new Pixels(60)); // evicts a while it's on screen
        Assert.False(a.Disposed);
        Assert.False(cache.TryAcquire("a", out _));

        cache.Release(shown);
        Assert.True(a.Disposed);
    }

    [Fact]
    public void ReleasedValueStillCachedIsKept()
    {
        var cache = Cache();
        var a = new Pixels(60);
        cache.Add("a", a);
        cache.TryAcquire("a", out _);

        cache.Release(a);

        Assert.False(a.Disposed);
        Assert.True(cache.TryAcquire("a", out _));
    }

    [Fact]
    public void ValueShownTwiceIsDisposedAfterTheLastRelease()
    {
        var cache = Cache();
        var a = new Pixels(60);
        cache.Add("a", a);
        cache.TryAcquire("a", out _);
        cache.TryAcquire("a", out _);
        cache.Add("b", new Pixels(60));

        cache.Release(a);
        Assert.False(a.Disposed);
        cache.Release(a);
        Assert.True(a.Disposed);
    }

    [Fact]
    public void AddAndAcquireCountsAsDisplayed()
    {
        var cache = Cache();
        var a = new Pixels(60);

        cache.AddAndAcquire("a", a);
        cache.Add("b", new Pixels(60));

        Assert.False(a.Disposed);
        cache.Release(a);
        Assert.True(a.Disposed);
    }

    [Fact]
    public void ReleasingAnUnknownValueIsHarmless()
    {
        var cache = Cache();
        var stray = new Pixels(10);

        cache.Release(stray);

        Assert.False(stray.Disposed);
    }
}
