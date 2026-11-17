using System.Text;

namespace Matinee.Jellyfin;

/// <summary>A signed-in user. <see cref="ToString"/> never prints the access token, so a session can be logged.</summary>
public sealed record JellyfinSession(Uri ServerUri, string UserId, string AccessToken, string? UserName = null)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ServerUri = {ServerUri}, UserId = {UserId}, UserName = {UserName}, AccessToken = ***");
        return true;
    }
}

/// <summary>A pending Quick Connect request: the user enters <see cref="Code"/> in another signed-in client.
/// <see cref="ToString"/> never prints the secret.</summary>
public sealed record QuickConnectCode(string Secret, string Code)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Code = {Code}, Secret = ***");
        return true;
    }
}

/// <summary>The server has Quick Connect turned off.</summary>
public sealed class QuickConnectUnavailableException : Exception
{
    public QuickConnectUnavailableException() : base("Quick Connect is turned off on this server.") { }
    public QuickConnectUnavailableException(string message) : base(message) { }
    public QuickConnectUnavailableException(string message, Exception inner) : base(message, inner) { }
}
