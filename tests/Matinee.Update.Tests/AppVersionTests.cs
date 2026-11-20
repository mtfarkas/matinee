namespace Matinee.Update.Tests;

public class AppVersionTests
{
    [Fact]
    public void ComparesNumerically()
    {
        Assert.True(new AppVersion(0, 10, 0) > new AppVersion(0, 9, 9));
        Assert.True(new AppVersion(1, 0, 0) > new AppVersion(0, 99, 99));
        Assert.Equal(0, new AppVersion(1, 2, 3).CompareTo(new AppVersion(1, 2, 3)));
    }

    [Fact]
    public void ParsesPlainAndBuildMetadataVersions()
    {
        Assert.True(AppVersion.TryParse("1.2.3", out var plain));
        Assert.Equal(new AppVersion(1, 2, 3), plain);
        Assert.True(AppVersion.TryParse("0.6.0+ff7f801", out var withBuild));
        Assert.Equal(new AppVersion(0, 6, 0), withBuild);
        Assert.Equal("0.6.0", withBuild.ToString());
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("1.2.3-beta")]
    [InlineData("1.2.3.4")]
    [InlineData("a.b.c")]
    [InlineData("1..3")]
    [InlineData("-1.2.3")]
    [InlineData("")]
    [InlineData(null)]
    public void RejectsWhatIsNotAReleaseVersion(string? text)
    {
        Assert.False(AppVersion.TryParse(text, out _));
    }
}
