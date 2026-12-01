using LyricOverlay.Core.Editor;

namespace LyricOverlay.Core.Tests.V3;

public sealed class EditorBatchLayoutTests
{
    private static readonly ElementBounds A = new(100, 200, 50, 40);
    private static readonly ElementBounds B = new(300, 400, 80, 60);

    [Fact]
    public void Align_FewerThanTwo_ReturnsInputs()
    {
        var result = BatchLayout.Align(new[] { A }, AlignMode.Left);

        Assert.Equal((100, 200), result[0]);
    }

    [Fact]
    public void Align_Left_LinesUpLeftEdgesAtUnionLeft()
    {
        var result = BatchLayout.Align(new[] { A, B }, AlignMode.Left);

        Assert.Equal((100, 200), result[0]);
        Assert.Equal((100, 400), result[1]);
    }

    [Fact]
    public void Align_Right_LinesUpRightEdgesAtUnionRight()
    {
        var result = BatchLayout.Align(new[] { A, B }, AlignMode.Right);

        // Union right edge = max(150, 380) = 380.
        Assert.Equal((330, 200), result[0]);
        Assert.Equal((300, 400), result[1]);
    }

    [Fact]
    public void Align_CenterHorizontal_CentersOnUnionMidline()
    {
        var result = BatchLayout.Align(new[] { A, B }, AlignMode.CenterHorizontal);

        // Union: left 100, right 380, midline 240.
        Assert.Equal(240 - 25, result[0].Left, 4);
        Assert.Equal(240 - 40, result[1].Left, 4);
    }

    [Fact]
    public void Align_Top_Middle_Bottom_LineUpVertically()
    {
        var top = BatchLayout.Align(new[] { A, B }, AlignMode.Top);
        Assert.Equal((100, 200), top[0]);
        Assert.Equal((300, 200), top[1]);

        var middle = BatchLayout.Align(new[] { A, B }, AlignMode.Middle);
        // Union: top 200, bottom 460, midline 330.
        Assert.Equal(330 - 20, middle[0].Top, 4);
        Assert.Equal(330 - 30, middle[1].Top, 4);

        var bottom = BatchLayout.Align(new[] { A, B }, AlignMode.Bottom);
        Assert.Equal((100, 420), bottom[0]);
        Assert.Equal((300, 400), bottom[1]);
    }

    [Fact]
    public void Distribute_FewerThanThree_ReturnsInputs()
    {
        var result = BatchLayout.Distribute(new[] { A, B }, horizontal: true);

        Assert.Equal((100, 200), result[0]);
        Assert.Equal((300, 400), result[1]);
    }

    [Fact]
    public void Distribute_Horizontal_EvensCenters_KeepsExtremes()
    {
        var first = new ElementBounds(0, 0, 40, 10);       // center x 20
        var middle = new ElementBounds(240, 50, 40, 10);   // center x 260 — squeezed right
        var last = new ElementBounds(400, 100, 40, 10);    // center x 420

        var result = BatchLayout.Distribute(new[] { middle, last, first }, horizontal: true);

        Assert.Equal((0, 0), result[2]);
        Assert.Equal((400, 100), result[1]);
        // Middle element's center moves to 220 (left 200); its top stays put.
        Assert.Equal(200, result[0].Left, 4);
        Assert.Equal(50, result[0].Top, 4);
    }

    [Fact]
    public void Distribute_Vertical_SortsByVerticalCenter()
    {
        var top = new ElementBounds(0, 0, 10, 20);       // center y 10
        var bottom = new ElementBounds(50, 200, 10, 20); // center y 210
        var squeezed = new ElementBounds(100, 10, 10, 20); // center y 20 — squeezed up

        var result = BatchLayout.Distribute(new[] { top, squeezed, bottom }, horizontal: false);

        Assert.Equal((0, 0), result[0]);
        Assert.Equal((50, 200), result[2]);
        // Centers even out to 10, 110, 210; the squeezed element's top moves to 100.
        Assert.Equal(100, result[1].Top, 4);
        Assert.Equal(100, result[1].Left, 4);
    }

    [Fact]
    public void Distribute_Vertical_MapsResultsBackInInputOrder()
    {
        // Elements named by input position: input [x=0 tall gap filler at odd x] etc.
        var a = new ElementBounds(1000, 0, 10, 20);
        var b = new ElementBounds(2000, 150, 10, 20);
        var c = new ElementBounds(3000, 300, 10, 20);

        var result = BatchLayout.Distribute(new[] { a, b, c }, horizontal: false);

        Assert.Equal(0, result[0].Top, 4);
        Assert.Equal(150, result[1].Top, 4);
        Assert.Equal(300, result[2].Top, 4);
        // X positions untouched by vertical distribution.
        Assert.Equal(1000, result[0].Left, 4);
    }
}
