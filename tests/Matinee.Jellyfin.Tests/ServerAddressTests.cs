namespace Matinee.Jellyfin.Tests;

public class ServerAddressTests
{
    [Theory]
    [InlineData("192.168.1.10:8096", "http://192.168.1.10:8096/")]
    [InlineData("http://pi.local:8096/", "http://pi.local:8096/")]
    [InlineData("https://media.example.com/jellyfin", "https://media.example.com/jellyfin/")]
    [InlineData("  pi.tailnet.ts.net:8096  ", "http://pi.tailnet.ts.net:8096/")]
    [InlineData("https://x/jellyfin/web/index.html", "https://x/jellyfin/")]
    [InlineData("http://pi.local:8096/web/#/home.html", "http://pi.local:8096/")]
    [InlineData("pi.local", "http://pi.local/")]
    [InlineData("HTTPS://Media.Example.com/Jellyfin/", "https://media.example.com/Jellyfin/")]
    public void Normalizes(string input, string expected) =>
        Assert.Equal(expected, ServerAddress.Normalize(input).ToString());

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ht!tp://")]
    [InlineData("ftp://pi.local")]
    public void GarbageThrowsFormatException(string input) =>
        Assert.Throws<FormatException>(() => ServerAddress.Normalize(input));
}
