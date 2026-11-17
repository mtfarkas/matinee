using Matinee.App.Features.Library;

namespace Matinee.App.Tests;

public class GridRowsTests
{
    [Theory]
    [InlineData(1280, 7)]
    [InlineData(1146, 7)] // exactly 7 cards + 6 gaps
    [InlineData(1145, 6)]
    [InlineData(100, 1)]
    [InlineData(0, 1)]
    public void ColumnsFitWidth(double width, int expected) => Assert.Equal(expected, GridRows.Columns(width, 150, 16));

    [Fact]
    public void RowsCoverAllItems()
    {
        var rows = GridRows.Build(1234, 7);

        Assert.Equal(177, rows.Count);
        Assert.Equal(new GridRow(0, 0, 7), rows[0]);
        Assert.Equal(new GridRow(176, 1232, 2), rows[^1]);
        Assert.Equal(1234, rows.Sum(r => r.Count));
    }

    [Fact]
    public void NoItemsNoRows() => Assert.Empty(GridRows.Build(0, 7));
}
