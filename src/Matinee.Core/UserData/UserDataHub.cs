namespace Matinee.Core.UserData;

/// <summary>A watched or favorite change for one item. Null means that flag didn't change.</summary>
public sealed record UserDataChange(string ItemId, bool? Played, bool? IsFavorite);

/// <summary>
/// Marks items watched or favorite and tells every open page. The change is announced before the server replies, so the
/// UI updates at once; if the call fails, the old value is announced and the error rethrown. The item passed in carries
/// the state the caller shows now (the value to go back to). Raise from the UI thread: handlers run on the caller's thread.
/// </summary>
public sealed class UserDataHub(IMediaServer server)
{
    private long _version;

    public event Action<UserDataChange>? Changed;

    /// <summary>Counts every announced change, reverts included, so a page can tell it went stale.</summary>
    public long Version => Interlocked.Read(ref _version);

    public Task SetPlayedAsync(MediaItem item, bool played) => ApplyAsync(
        new UserDataChange(item.Id, played, null), new UserDataChange(item.Id, item.Played, null),
        () => server.SetPlayedAsync(item.Id, played, CancellationToken.None));

    public Task SetFavoriteAsync(MediaItem item, bool favorite) => ApplyAsync(
        new UserDataChange(item.Id, null, favorite), new UserDataChange(item.Id, null, item.IsFavorite),
        () => server.SetFavoriteAsync(item.Id, favorite, CancellationToken.None));

    private async Task ApplyAsync(UserDataChange change, UserDataChange revert, Func<Task> call)
    {
        Announce(change);
        try
        {
            await call();
        }
        catch
        {
            Announce(revert);
            throw;
        }
    }

    private void Announce(UserDataChange change)
    {
        Interlocked.Increment(ref _version);
        Changed?.Invoke(change);
    }
}
