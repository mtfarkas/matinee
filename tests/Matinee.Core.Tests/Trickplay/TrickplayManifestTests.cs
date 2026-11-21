using Matinee.Core.Trickplay;

namespace Matinee.Core.Tests.Trickplay;

public class TrickplayManifestTests
{
    private static readonly TrickplayManifest Manifest = new(320, 180, 10, 10, 132, TimeSpan.FromSeconds(10));

    [Fact]
    public void CellMath()
    {
        Assert.Equal((0, 0, 0), Manifest.CellFor(TimeSpan.Zero));
        Assert.Equal((0, 320, 0), Manifest.CellFor(TimeSpan.FromSeconds(15)));
        Assert.Equal((0, 320, 180), Manifest.CellFor(TimeSpan.FromSeconds(115))); // n = 11: row 1, column 1
        Assert.Equal((1, 0, 0), Manifest.CellFor(TimeSpan.FromSeconds(1005)));   // n = 100: the second tile
        Assert.Equal((1, 320, 300 * 0 + 540), Manifest.CellFor(TimeSpan.FromSeconds(5000))); // past the end: the last (n = 131)
        Assert.Equal((0, 0, 0), Manifest.CellFor(TimeSpan.FromSeconds(-5)));
    }

    [Fact]
    public void SameSheet()
    {
        Assert.True(Manifest.SameSheet(TimeSpan.FromSeconds(985), TimeSpan.FromSeconds(995)));   // n = 98, 99
        Assert.False(Manifest.SameSheet(TimeSpan.FromSeconds(995), TimeSpan.FromSeconds(1005)));  // n = 99, 100
        Assert.True(Manifest.SameSheet(TimeSpan.FromSeconds(1005), TimeSpan.FromSeconds(5000))); // past the end: the last sheet
    }
}
