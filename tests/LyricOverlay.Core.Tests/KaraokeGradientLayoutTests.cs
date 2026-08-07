using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class KaraokeGradientLayoutTests
{
    [Fact]
    public void Left_FillsFromLeftEdge()
    {
        var stops = KaraokeGradientLayout.Build("Left", 0.4);

        Assert.Equal(KaraokeGradientLayout.StopCount, stops.Length);
        Assert.Equal((0.0, true), stops[0]);
        Assert.Equal((0.4, true), stops[1]);
        Assert.Equal((0.4, false), stops[2]);
        Assert.Equal((1.0, false), stops[3]);
    }

    [Fact]
    public void Right_FillsFromRightEdge()
    {
        var stops = KaraokeGradientLayout.Build("Right", 0.4);

        Assert.Equal((0.0, false), stops[0]);
        Assert.Equal((0.6, false), stops[1]);
        Assert.Equal((0.6, true), stops[2]);
        Assert.Equal((1.0, true), stops[3]);
    }

    [Fact]
    public void Center_FillsFromCenterOutward()
    {
        var stops = KaraokeGradientLayout.Build("Center", 0.4);

        Assert.Equal((0.0, false), stops[0]);
        Assert.Equal((0.2, false), stops[1]);
        Assert.Equal((0.2, true), stops[2]);
        Assert.Equal((0.8, true), stops[3]);
        Assert.Equal((0.8, false), stops[4]);
        Assert.Equal((1.0, false), stops[5]);
    }

    [Fact]
    public void UnknownAlignment_FallsBackToCenter()
    {
        var stops = KaraokeGradientLayout.Build("Martian", 0.5);

        Assert.Equal((0.25, true), stops[2]);
        Assert.Equal((0.75, true), stops[3]);
    }

    [Fact]
    public void Fraction_ClampedToUnitRange()
    {
        var below = KaraokeGradientLayout.Build("Left", -1.0);
        var above = KaraokeGradientLayout.Build("Left", 2.0);

        Assert.Equal((0.0, true), below[1]);
        Assert.Equal((1.0, true), above[1]);
    }

    [Fact]
    public void Left_AtZeroFraction_NoCompletedRegion()
    {
        var stops = KaraokeGradientLayout.Build("Left", 0);

        Assert.Equal(0, CompletedWidth(stops), 6);
    }

    [Fact]
    public void Right_AtFullFraction_AllCompleted()
    {
        var stops = KaraokeGradientLayout.Build("Right", 1);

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
