using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.Core.Tests;

public sealed class LyricLineLocatorTests
{
    private static readonly LyricLine[] Lines =
    {
        new(10.0, "first", null),
        new(20.0, "second", null),
        new(30.0, "third", null),
    };

    [Fact]
    public void Locate_PositionBeforeFirstLine_ReturnsFirstLineAtFractionZero()
    {
        var (index, fraction) = LyricLineLocator.Locate(3.0, Lines);

        Assert.Equal(0, index);
        Assert.Equal(0, fraction);
    }

    [Fact]
    public void Locate_ExactlyOnLineStart_ReturnsThatLineAtFractionZero()
    {
        var (index, fraction) = LyricLineLocator.Locate(20.0, Lines);

        Assert.Equal(1, index);
        Assert.Equal(0, fraction);
    }

    [Fact]
    public void Locate_MidLine_ReturnsInterpolatedFraction()
    {
        var (index, fraction) = LyricLineLocator.Locate(17.5, Lines);

        Assert.Equal(0, index);
        Assert.Equal(0.75, fraction, 4);
    }

    [Fact]
    public void Locate_AfterLastLine_ReturnsLastLineAtFractionOne()
    {
        var (index, fraction) = LyricLineLocator.Locate(99.0, Lines);

        Assert.Equal(2, index);
        Assert.Equal(1, fraction);
    }

    [Fact]
    public void Locate_ExactlyOnLastLineStart_ReturnsLastLineAtFractionOne()
    {
        var (index, fraction) = LyricLineLocator.Locate(30.0, Lines);

        Assert.Equal(2, index);
        Assert.Equal(1, fraction);
    }

    [Fact]
    public void Locate_FrozenPosition_ReturnsSameFractionAsBefore()
    {
        var first = LyricLineLocator.Locate(17.5, Lines);
        var second = LyricLineLocator.Locate(17.5, Lines);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Locate_SeekBackward_CorrectsLineAndFraction()
    {
        var afterSeek = LyricLineLocator.Locate(14.0, Lines);

        Assert.Equal(0, afterSeek.Index);
        Assert.Equal(0.4, afterSeek.Fraction, 4);
    }

    [Fact]
    public void Locate_ZeroDurationGap_ResolvesToLastCoincidentLine()
    {
        var lines = new[]
        {
            new LyricLine(0.0, "intro", null),
            new LyricLine(10.0, "a", null),
            new LyricLine(10.0, "b", null),
            new LyricLine(20.0, "c", null),
        };

        var (index, fraction) = LyricLineLocator.Locate(10.0, lines);

        Assert.Equal(2, index);
        Assert.Equal(0, fraction);
    }

    [Fact]
    public void Locate_EmptyLines_ReturnsNegativeIndex()
    {
        var (index, fraction) = LyricLineLocator.Locate(5.0, Array.Empty<LyricLine>());

        Assert.Equal(-1, index);
        Assert.Equal(0, fraction);
    }
}
