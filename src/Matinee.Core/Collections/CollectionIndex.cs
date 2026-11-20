namespace Matinee.Core.Collections;

/// <summary>
/// Which collections contain an item. Jellyfin's item doesn't say, so the index lists every collection and its direct
/// members once, shares that build between callers, and keeps it until <see cref="Invalidate"/>. A failed build is
/// dropped, so the next call tries again.
/// </summary>
public sealed class CollectionIndex(IMediaServer server)
{
    private const int PageSize = 100, ParallelRequests = 4;

    private readonly Lock _gate = new();
    private Task<IReadOnlyDictionary<string, List<MediaItem>>>? _build;

    /// <summary>The collections, by name, whose direct members include <paramref name="itemId"/>. The caller's token
    /// only stops the wait; the shared build runs on.</summary>
    public async Task<IReadOnlyList<MediaItem>> ContainingAsync(string itemId, CancellationToken ct)
    {
        Task<IReadOnlyDictionary<string, List<MediaItem>>> build;
        lock (_gate)
        {
            if (_build is null || _build.IsFaulted || _build.IsCanceled) _build = BuildAsync();
            build = _build;
        }
        var map = await build.WaitAsync(ct).ConfigureAwait(false);
        return map.TryGetValue(itemId, out var collections) ? collections : [];
    }

    public void Invalidate()
    {
        lock (_gate) _build = null;
    }

    private async Task<IReadOnlyDictionary<string, List<MediaItem>>> BuildAsync()
    {
        var map = new Dictionary<string, List<MediaItem>>();
        var libraries = await server.GetLibrariesAsync(CancellationToken.None).ConfigureAwait(false);
        var collections = new List<MediaItem>();
        foreach (var library in libraries.Where(l => l.Kind == LibraryKind.Collections))
            collections.AddRange(await AllAsync((start, ct) =>
                server.GetLibraryItemsAsync(library, LibraryQuery.Default, start, PageSize, ct)).ConfigureAwait(false));

        var members = new Dictionary<MediaItem, IReadOnlyList<MediaItem>>();
        await Parallel.ForEachAsync(collections, new ParallelOptions { MaxDegreeOfParallelism = ParallelRequests },
            async (collection, ct) =>
            {
                var items = await AllAsync((start, c) =>
                    server.GetCollectionItemsAsync(collection.Id, LibraryQuery.Default, start, PageSize, c), ct).ConfigureAwait(false);
                lock (members) members[collection] = items;
            }).ConfigureAwait(false);

        foreach (var (collection, items) in members.OrderBy(m => m.Key.Name, StringComparer.CurrentCultureIgnoreCase))
        foreach (var item in items)
        {
            if (!map.TryGetValue(item.Id, out var list)) map[item.Id] = list = [];
            list.Add(collection);
        }
        return map;
    }

    private static async Task<IReadOnlyList<MediaItem>> AllAsync(Func<int, CancellationToken, Task<PagedResult<MediaItem>>> page,
        CancellationToken ct = default)
    {
        var all = new List<MediaItem>();
        while (true)
        {
            var result = await page(all.Count, ct).ConfigureAwait(false);
            all.AddRange(result.Items);
            if (result.Items.Count == 0 || all.Count >= result.TotalCount) return all;
        }
    }
}
