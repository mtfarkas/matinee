namespace Matinee.App.Images;

/// <summary>
/// An LRU cache of disposable values (decoded bitmaps) that knows which values are on screen. An evicted value is
/// disposed at once if nothing displays it, otherwise when its last display releases it. This bounds native memory
/// (decoded pixels live outside the GC heap, so the GC barely notices them) without ever disposing a bitmap
/// that an Image is still drawing.
/// </summary>
public sealed class DisplayTrackedCache<TKey, TValue> where TKey : notnull where TValue : class, IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<TValue, int> _displays = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<TValue> _evicted = new(ReferenceEqualityComparer.Instance);
    private readonly LruCache<TKey, TValue> _cache;

    public DisplayTrackedCache(long budget, Func<TValue, long> cost) =>
        _cache = new LruCache<TKey, TValue>(budget, cost, disposeEvicted: false, onEvicted: OnEvicted);

    public long TotalCost => _cache.TotalCost;

    /// <summary>A cached value, counted as displayed until <see cref="Release"/>.</summary>
    public bool TryAcquire(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (!_cache.TryGet(key, out value)) return false;
            Displayed(value);
            return true;
        }
    }

    public void Add(TKey key, TValue value) => _cache.Add(key, value);

    /// <summary>Caches a freshly decoded value that is about to be displayed.</summary>
    public void AddAndAcquire(TKey key, TValue value)
    {
        lock (_gate) Displayed(value);
        _cache.Add(key, value);
    }

    /// <summary>A display stopped showing <paramref name="value"/>.</summary>
    public void Release(TValue value)
    {
        lock (_gate)
        {
            if (!_displays.TryGetValue(value, out var count)) return;
            if (count > 1)
            {
                _displays[value] = count - 1;
                return;
            }
            _displays.Remove(value);
            if (!_evicted.Remove(value)) return;
        }
        value.Dispose();
    }

    private void Displayed(TValue value) => _displays[value] = _displays.GetValueOrDefault(value) + 1;

    private void OnEvicted(TValue value)
    {
        lock (_gate)
        {
            if (_displays.ContainsKey(value))
            {
                _evicted.Add(value); // disposed on its last release
                return;
            }
        }
        value.Dispose();
    }
}
