using System.Net;
using Matinee.Jellyfin.Dto;

namespace Matinee.Jellyfin;

/// <summary>Username/password login and Quick Connect. The <c>server</c> arguments are normalized base URIs
/// (see <see cref="ServerAddress"/>).</summary>
public sealed class JellyfinAuthenticator(HttpClient http, JellyfinClientInfo client)
{
    public async Task<JellyfinSession> LoginAsync(Uri server, string username, string password, CancellationToken ct)
    {
        var body = JellyfinHttp.Json(new AuthenticateByNameRequest(username, password), JellyfinJsonContext.Default.AuthenticateByNameRequest);
        using var request = JellyfinHttp.Request(HttpMethod.Post, server, "Users/AuthenticateByName", client, null, body);
        var result = await JellyfinHttp.SendAsync(http, request, JellyfinJsonContext.Default.AuthenticationResultDto, ct).ConfigureAwait(false);
        return ToSession(server, result);
    }

    public async Task<QuickConnectCode> InitiateQuickConnectAsync(Uri server, CancellationToken ct)
    {
        using var request = JellyfinHttp.Request(HttpMethod.Post, server, "QuickConnect/Initiate", client, null);
        QuickConnectResultDto result;
        try
        {
            result = await JellyfinHttp.SendAsync(http, request, JellyfinJsonContext.Default.QuickConnectResultDto, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is AuthExpiredException or HttpRequestException { StatusCode: HttpStatusCode.Forbidden })
        {
            // Jellyfin refuses Initiate when Quick Connect is disabled; that isn't an expired login.
            throw new QuickConnectUnavailableException("Quick Connect is turned off on this server.", e);
        }
        return result is { Secret: { Length: > 0 } secret, Code: { Length: > 0 } code }
            ? new QuickConnectCode(secret, code)
            : throw new InvalidDataException("Quick Connect response is missing the secret or code.");
    }

    public async Task<bool> IsQuickConnectApprovedAsync(Uri server, string secret, CancellationToken ct)
    {
        using var request = JellyfinHttp.Request(HttpMethod.Get, server,
            $"QuickConnect/Connect?secret={Uri.EscapeDataString(secret)}", client, null);
        var result = await JellyfinHttp.SendAsync(http, request, JellyfinJsonContext.Default.QuickConnectResultDto, ct).ConfigureAwait(false);
        return result.Authenticated;
    }

    public async Task<JellyfinSession> CompleteQuickConnectAsync(Uri server, string secret, CancellationToken ct)
    {
        var body = JellyfinHttp.Json(new QuickConnectAuthenticateRequest(secret), JellyfinJsonContext.Default.QuickConnectAuthenticateRequest);
        using var request = JellyfinHttp.Request(HttpMethod.Post, server, "Users/AuthenticateWithQuickConnect", client, null, body);
        var result = await JellyfinHttp.SendAsync(http, request, JellyfinJsonContext.Default.AuthenticationResultDto, ct).ConfigureAwait(false);
        return ToSession(server, result);
    }

    /// <summary>Revokes the session's token on the server. Best effort: sign-out must work offline too,
    /// so every failure except the caller's own cancellation is ignored.</summary>
    public async Task LogoutAsync(JellyfinSession session, CancellationToken ct)
    {
        try
        {
            using var request = JellyfinHttp.Request(HttpMethod.Post, session.ServerUri, "Sessions/Logout", client, session.AccessToken);
            await JellyfinHttp.SendAsync(http, request, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is not OutOfMemoryException)
        {
        }
    }

    private static JellyfinSession ToSession(Uri server, AuthenticationResultDto result) =>
        result is { User.Id: { Length: > 0 } userId, AccessToken: { Length: > 0 } token }
            ? new JellyfinSession(server, userId, token, result.User.Name)
            : throw new InvalidDataException("Authentication response is missing the user id or access token.");
}
