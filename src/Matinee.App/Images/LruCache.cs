namespace Matinee.App.Images;

/// <summary>A thread-safe least-recently-used cache bounded by total cost (e.g. decoded pixel bytes).</summary>
public sealed class LruCache<TKey, TValue>(long budget, Func<TValue, long> cost, bool disposeEvicted = true, Action<TValue>? onEvicted = null)
    where TKey : notnull
{
    private readonly Lock _gate = new();
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value, long Cost)>> _map = [];
    private readonly LinkedList<(TKey Key, TValue Value, long Cost)> _order = new(); // most recent first

    public long TotalCost { get; private set; }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }
        value = default!;
        return false;
    }

    public void Add(TKey key, TValue value)
    {
        var evicted = new List<TValue>();
        lock (_gate)
        {
            if (_map.Remove(key, out var existing))
            {
                _order.Remove(existing);
                TotalCost -= existing.Value.Cost;
                if (!ReferenceEquals(existing.Value.Value, value)) evicted.Add(existing.Value.Value);
            }
            var itemCost = cost(value);
            _map[key] = _order.AddFirst((key, value, itemCost));
            TotalCost += itemCost;

            // Evict from the old end; the item just added always stays.
            while (TotalCost > budget && _order.Last is { } last && last != _order.First)
            {
                _order.RemoveLast();
                _map.Remove(last.Value.Key);
                TotalCost -= last.Value.Cost;
                evicted.Add(last.Value.Value);
            }
        }
        foreach (var item in evicted)
        {
            onEvicted?.Invoke(item);
            if (disposeEvicted) (item as IDisposable)?.Dispose();
        }
    }
}
