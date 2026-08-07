using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class KaraokeGradientLayoutTests
{
    private static readonly double[] Fractions = [0, 0.25, 0.5, 0.75, 1];

    [Theory]
    [InlineData(ElementAlignment.Left)]
    [InlineData(ElementAlignment.Right)]
    [InlineData(ElementAlignment.Center)]
    public void CompletedWidth_EqualsFraction_ForEveryAlignment(ElementAlignment alignment)
    {
        foreach (var f in Fractions)
        {
            var stops = KaraokeGradientLayout.Build(alignment, f);

            Assert.Equal(KaraokeGradientLayout.StopCount, stops.Length);
            Assert.Equal(f, CompletedWidth(stops), 6);
        }
    }

    [Fact]
    public void Left_FillsFromLeftEdge()
    {
        var stops = KaraokeGradientLayout.Build(ElementAlignment.Left, 0.4);

        Assert.True(stops[0].Completed);
        Assert.False(stops[2].Completed);
        Assert.False(stops[^1].Completed);
        Assert.Equal(0.4, stops[1].Offset, 6);
    }

    [Fact]
    public void Right_FillsFromRightEdge()
    {
        var stops = KaraokeGradientLayout.Build(ElementAlignment.Right, 0.4);

        Assert.False(stops[0].Completed);
        Assert.True(stops[2].Completed);
        Assert.True(stops[^1].Completed);
        Assert.Equal(0.6, stops[1].Offset, 6);
    }

    [Fact]
    public void Center_CompletedRegion_ExpandsFromCenterTowardBothEnds()
    {
        var stops = KaraokeGradientLayout.Build(ElementAlignment.Center, 0.4);

        Assert.True(stops[0].Completed);
        Assert.True(stops[1].Completed);
        Assert.False(stops[2].Completed);
        Assert.False(stops[3].Completed);
        Assert.True(stops[4].Completed);
        Assert.True(stops[5].Completed);
        Assert.Equal(0.2, stops[1].Offset, 6);
        Assert.Equal(0.8, stops[4].Offset, 6);
    }

    [Fact]
    public void Fraction_ClampedToUnitRange()
    {
        var below = KaraokeGradientLayout.Build(ElementAlignment.Left, -1.0);
        var above = KaraokeGradientLayout.Build(ElementAlignment.Left, 2.0);

        Assert.Equal(0, CompletedWidth(below), 6);
        Assert.Equal(1, CompletedWidth(above), 6);
    }

    [Fact]
    public void Center_AtZeroFraction_NothingCompleted()
    {
        var stops = KaraokeGradientLayout.Build(ElementAlignment.Center, 0);

        Assert.Equal(0, CompletedWidth(stops), 6);
    }

    [Fact]
    public void Center_AtFullFraction_AllCompleted()
    {
        var stops = KaraokeGradientLayout.Build(ElementAlignment.Center, 1);

        Assert.Equal(1, CompletedWidth(stops), 6);
    }

    /// <summary>Total span of gradient covered by the completed color.</summary>
    private static double CompletedWidth((double Offset, bool Completed)[] stops)
    {
        var width = 0.0;
        for (var i = 0; i < stops.Length - 1; i++)
        {
            if (stops[i].Completed)
            {
                width += stops[i + 1].Offset - stops[i].Offset;
            }
        }

        return width;
    }
}
