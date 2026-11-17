using System.Globalization;
using System.Net;
using System.Text;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Matinee.Jellyfin;

internal static class JellyfinHttp
{
    /// <summary>The token always travels in this header, never in a URL.</summary>
    public static string AuthorizationHeader(JellyfinClientInfo client, string? token)
    {
        var header = $"MediaBrowser Client=\"Matinee\", Device=\"{Quote(client.DeviceName)}\", " +
                     $"DeviceId=\"{Quote(client.DeviceId)}\", Version=\"{Quote(client.Version)}\"";
        return token is null ? header : header + $", Token=\"{Quote(token)}\"";
    }

    /// <summary>Builds a request relative to the server base. The leading slash is dropped so a path base
    /// like <c>/jellyfin/</c> survives.</summary>
    public static HttpRequestMessage Request(HttpMethod method, Uri server, string relative,
        JellyfinClientInfo client, string? token, HttpContent? content = null)
    {
        // Without a trailing slash, relative resolution would drop the last segment of a path base ("/jellyfin").
        if (!server.AbsolutePath.EndsWith('/')) server = new UriBuilder(server) { Path = server.AbsolutePath + "/" }.Uri;
        var request = new HttpRequestMessage(method, new Uri(server, relative.TrimStart('/'))) { Content = content };
        request.Headers.TryAddWithoutValidation("Authorization", AuthorizationHeader(client, token));
        return request;
    }

    public static HttpContent Json<T>(T value, JsonTypeInfo<T> type) => JsonContent.Create(value, type);

    public static async Task<T> SendAsync<T>(HttpClient http, HttpRequestMessage req, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        EnsureSuccess(response, req);
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync(stream, type, ct).ConfigureAwait(false)
               ?? throw new InvalidDataException($"Empty response from {req.RequestUri?.AbsolutePath}.");
    }

    /// <summary>For endpoints whose response body is ignored.</summary>
    public static async Task SendAsync(HttpClient http, HttpRequestMessage req, CancellationToken ct)
    {
        using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        EnsureSuccess(response, req);
    }

    public static void EnsureSuccess(HttpResponseMessage response, HttpRequestMessage req)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new AuthExpiredException();
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Jellyfin returned {(int)response.StatusCode} {response.ReasonPhrase} for {req.RequestUri?.AbsolutePath}.",
                null, response.StatusCode);
    }

    /// <summary>Makes a header field value safe: a double quote would end the field early, and
    /// SocketsHttpHandler rejects non-ASCII header values (e.g. a PC named "Máté-PC"), which would fail every
    /// request. Accents are stripped ("Mate-PC"); anything else outside printable ASCII becomes '?'.</summary>
    private static string Quote(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(c switch
            {
                '"' => '\'',
                >= ' ' and <= '~' => c,
                _ => '?',
            });
        }
        return builder.ToString();
    }
}
