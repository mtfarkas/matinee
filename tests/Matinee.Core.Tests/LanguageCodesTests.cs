using Matinee.Core;

namespace Matinee.Core.Tests;

public class LanguageCodesTests
{
    [Theory]
    [InlineData("en", "eng")]
    [InlineData("ENG", "eng")]
    [InlineData("de", "ger")]
    [InlineData("deu", "ger")]
    [InlineData("fr", "fre")]
    [InlineData("fra", "fre")]
    [InlineData("hu", "hun")]
    [InlineData("ja", "jpn")]
    [InlineData("jpn", "jpn")]
    [InlineData(null, "und")]
    [InlineData("", "und")]
    [InlineData("  ", "und")]
    [InlineData("xx", "xx")]
    [InlineData("en-US", "eng")]
    public void Normalize(string? input, string expected) =>
        Assert.Equal(expected, LanguageCodes.Normalize(input));
}
