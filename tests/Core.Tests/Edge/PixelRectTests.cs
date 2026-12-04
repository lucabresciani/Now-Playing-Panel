using NowPlayingPanel.Core.Edge;

namespace NowPlayingPanel.Tests.Edge;

public class PixelRectTests
{
    private static readonly PixelRect R = new(10, 20, 110, 70);

    [Theory]
    [InlineData(10, 20, true)]    // top-left is inclusive
    [InlineData(109, 69, true)]   // last pixel inside
    [InlineData(110, 50, false)]  // Right is exclusive
    [InlineData(50, 70, false)]   // Bottom is exclusive
    [InlineData(9, 50, false)]
    [InlineData(50, 19, false)]
    [InlineData(60, 45, true)]
    public void Contains_TreatsRightAndBottomAsExclusive(int x, int y, bool expected) =>
        Assert.Equal(expected, R.Contains(x, y));

    [Fact]
    public void WidthAndHeight()
    {
        Assert.Equal(100, R.Width);
        Assert.Equal(50, R.Height);
    }

    [Theory]
    [InlineData(8, 2, 12, 118, 78)]
    [InlineData(0, 10, 20, 110, 70)]
    [InlineData(-5, 15, 25, 105, 65)]
    public void Inflate_GrowsEverySide(int d, int left, int top, int right, int bottom) =>
        Assert.Equal(new PixelRect(left, top, right, bottom), R.Inflate(d));
}
