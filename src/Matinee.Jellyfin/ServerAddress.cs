namespace Matinee.Jellyfin;

/// <summary>Turns whatever the user typed ("pi:8096", "https://x/jellyfin/web/index.html", ...) into a base URI
/// with scheme, host, port and path base, always ending in '/'.</summary>
public static class ServerAddress
{
    public static Uri Normalize(string input)
    {
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text)) throw new FormatException("Enter a server address.");
        if (!text.Contains("://", StringComparison.Ordinal)) text = "http://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
            throw new FormatException($"'{input}' is not a valid server address.");

        // Keep the path base (reverse-proxy prefix); drop the web client part and anything after it.
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var web = Array.FindIndex(segments, s => s.Equals("web", StringComparison.OrdinalIgnoreCase));
        var kept = web >= 0 ? segments[..web] : segments;
        var path = kept.Length == 0 ? "/" : "/" + string.Join('/', kept) + "/";

        return new UriBuilder(uri.Scheme, uri.Host, uri.IsDefaultPort ? -1 : uri.Port, path).Uri;
    }
}
