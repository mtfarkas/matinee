namespace Matinee.Jellyfin;

/// <summary>The server answered 401: wrong credentials, or the access token expired or was revoked.
/// The UI sends the user back to login.</summary>
public sealed class AuthExpiredException : Exception
{
    public AuthExpiredException() : base("The server rejected the credentials or access token (401).") { }
    public AuthExpiredException(string message) : base(message) { }
    public AuthExpiredException(string message, Exception inner) : base(message, inner) { }
}
