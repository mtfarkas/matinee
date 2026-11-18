using System.Text.RegularExpressions;

namespace Matinee.Mpv;

/// <summary>mpv log lines can carry the Authorization header or a token query parameter, so they're redacted before
/// they go anywhere.</summary>
public static partial class MpvLog
{
    public static string Redact(string line) =>
        TokenPattern().Replace(line, m => m.Groups["key"].Value + m.Groups["q"].Value + "***" + m.Groups["q"].Value);

    // Token="…" or Token=… (the header), api_key=… / ApiKey=… (URLs).
    [GeneratedRegex("""(?<key>\b(?:Token|api_key|ApiKey)=)(?:(?<q>")[^"]*"|(?<q>)[^\s&",;]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex TokenPattern();
}
