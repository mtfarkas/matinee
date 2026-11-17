using Matinee.Core.Account;
using Matinee.Jellyfin;

namespace Matinee.App.Navigation;

/// <summary>
/// Wraps server calls. An expired or revoked token (401, <see cref="AuthExpiredException"/>) deletes the stored token
/// and sends the user to login exactly once, however many calls fail together. Other exceptions pass through.
/// The (non-secret) account file stays, so login can offer the same server again.
/// </summary>
public sealed class SessionGuard(RootViewModel root, ISecretStore secrets)
{
    public const string ExpiredMessage = "Your session expired. Sign in again.";
    private int _expired;

    public async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (AuthExpiredException)
        {
            if (Interlocked.Exchange(ref _expired, 1) == 1) return;
            secrets.DeleteToken();
            root.ShowLogin(ExpiredMessage);
        }
    }

    /// <summary>After a new sign-in, so a later expiry is handled again.</summary>
    public void Reset() => Interlocked.Exchange(ref _expired, 0);
}
