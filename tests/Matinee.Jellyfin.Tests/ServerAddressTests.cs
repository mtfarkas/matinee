namespace Matinee.Jellyfin.Tests;

public class ServerAddressTests
{
    [Theory]
    [InlineData("192.0.2.10:8096", "http://192.0.2.10:8096/")]
    [InlineData("http://jellyfin.example.com:8096/", "http://jellyfin.example.com:8096/")]
    [InlineData("https://media.example.com/jellyfin", "https://media.example.com/jellyfin/")]
    [InlineData("  jellyfin.example.com:8096  ", "http://jellyfin.example.com:8096/")]
    [InlineData("https://x/jellyfin/web/index.html", "https://x/jellyfin/")]
    [InlineData("http://jellyfin.example.com:8096/web/#/home.html", "http://jellyfin.example.com:8096/")]
    [InlineData("jellyfin.example.com", "http://jellyfin.example.com/")]
    [InlineData("HTTPS://Media.Example.com/Jellyfin/", "https://media.example.com/Jellyfin/")]
    public void Normalizes(string input, string expected) =>
        Assert.Equal(expected, ServerAddress.Normalize(input).ToString());

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ht!tp://")]
    [InlineData("ftp://jellyfin.example.com")]
    public void GarbageThrowsFormatException(string input) =>
        Assert.Throws<FormatException>(() => ServerAddress.Normalize(input));
}
