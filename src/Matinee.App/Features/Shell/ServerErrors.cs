namespace Matinee.App.Features.Shell;

/// <summary>How a failed server call reads to the user. The wording stays with each screen; this only classifies.</summary>
public static class ServerErrors
{
    /// <summary>Connection failures and timeouts (HttpClient reports a timeout as a cancellation).</summary>
    public static bool IsUnreachable(Exception error) => error is HttpRequestException or TaskCanceledException or TimeoutException;

    /// <summary>A proxy's HTML page, a truncated body, a reply missing fields.</summary>
    public static bool IsUnexpectedReply(Exception error) => error is System.Text.Json.JsonException or InvalidDataException;
}
