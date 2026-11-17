using Matinee.App.Images;

namespace Matinee.App.Tests;

public class LruCacheTests
{
    private sealed class Item(long size) : IDisposable
    {
        public long Size { get; } = size;
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void LruEvictsLeastRecentlyUsedOverBudget()
    {
        var cache = new LruCache<string, Item>(100, i => i.Size);
        cache.Add("a", new Item(40));
        cache.Add("b", new Item(40));
        Assert.True(cache.TryGet("a", out _)); // touch a, so b is now least recently used

        cache.Add("c", new Item(40));

        Assert.True(cache.TryGet("a", out _));
        Assert.False(cache.TryGet("b", out _));
        Assert.True(cache.TryGet("c", out _));
        Assert.Equal(80, cache.TotalCost);
    }

    [Fact]
    public void ReplacingAKeyUpdatesCost()
    {
        var cache = new LruCache<string, Item>(100, i => i.Size);
        cache.Add("a", new Item(40));
        cache.Add("a", new Item(10));

        Assert.Equal(10, cache.TotalCost);
    }

    [Fact]
    public void LruDisposesEvictedValues()
    {
        var cache = new LruCache<string, Item>(50, i => i.Size, disposeEvicted: true);
        var first = new Item(40);
        cache.Add("a", first);

        cache.Add("b", new Item(40));

        Assert.True(first.Disposed);
    }

    [Fact]
    public void EvictedValuesAreNotDisposedWhenDisabled()
    {
        var cache = new LruCache<string, Item>(50, i => i.Size, disposeEvicted: false);
        var first = new Item(40);
        cache.Add("a", first);

        cache.Add("b", new Item(40));

        Assert.False(first.Disposed);
        Assert.False(cache.TryGet("a", out _));
    }
}
