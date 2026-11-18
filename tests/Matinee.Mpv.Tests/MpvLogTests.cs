namespace Matinee.Mpv.Tests;

public class MpvLogTests
{
    [Fact]
    public void RedactRemovesTokens()
    {
        var header = MpvLog.Redact("Authorization: MediaBrowser Client=\"Matinee\", Token=\"abc123\"");
        Assert.Contains("Token=\"***\"", header);
        Assert.DoesNotContain("abc123", header);

        Assert.Equal("http://x/a?api_key=***&x=1", MpvLog.Redact("http://x/a?api_key=abc123&x=1"));
        Assert.Equal("ApiKey=***", MpvLog.Redact("ApiKey=abc123"));
        Assert.Equal("Token=*** rest", MpvLog.Redact("Token=abc123 rest"));
        Assert.Equal("[ffmpeg] http: HTTP error 404", MpvLog.Redact("[ffmpeg] http: HTTP error 404"));
    }
}
