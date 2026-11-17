using Matinee.App.Images;

namespace Matinee.App.Tests;

public class ImageSizesTests
{
    [Theory]
    [InlineData(150, 1.25, 240)]
    [InlineData(320, 1.0, 320)]
    [InlineData(321, 1.0, 480)]
    [InlineData(150, 1.0, 160)]
    [InlineData(1, 1.0, 160)]
    [InlineData(320, 2.0, 640)]
    [InlineData(5000, 1.0, 1920)]
    public void BucketRoundsUpWithScaling(double width, double scaling, int expected) =>
        Assert.Equal(expected, ImageSizes.Bucket(width, scaling));

    [Fact]
    public void NonPositiveInputsFallBackToSmallestBucket()
    {
        Assert.Equal(160, ImageSizes.Bucket(0, 1));
        Assert.Equal(160, ImageSizes.Bucket(double.NaN, 1));
        Assert.Equal(160, ImageSizes.Bucket(300, 0));
    }
}
