using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Tests;

public sealed class ProgressTimeTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(3.42, "0:03")]
    [InlineData(42.6, "0:43")]
    [InlineData(59.4, "0:59")]
    [InlineData(60.1, "1:00")]
    [InlineData(225.4, "3:45")]
    [InlineData(225.6, "3:46")]
    [InlineData(3680.2, "61:20")]
    public void FormatSeconds_ProducesMinuteColonSecondText(double seconds, string expected)
    {
        Assert.Equal(expected, ProgressTime.FormatSeconds(seconds));
    }

    [Fact]
    public void FormatSeconds_Negative_ClampsToZero()
    {
        Assert.Equal("0:00", ProgressTime.FormatSeconds(-5));
    }

    [Fact]
    public void Format_PositionsAndTotalAreJoinedWithSlash()
    {
        Assert.Equal("0:43 / 4:05", ProgressTime.FormatTrackTime(42.6, 245.4));
    }

    [Fact]
    public void Format_UnknownTotal_ShowsPlaceholder()
    {
        Assert.Equal("0:10 / --:--", ProgressTime.FormatTrackTime(10, 0));
        Assert.Equal("0:10 / --:--", ProgressTime.FormatTrackTime(10, -1));
    }

    [Theory]
    [InlineData(30, 60, 0.5)]
    [InlineData(0, 60, 0.0)]
    [InlineData(70, 60, 1.0)]
    [InlineData(-5, 60, 0.0)]
    [InlineData(30, 0, 0.0)]
    [InlineData(30, -1, 0.0)]
    public void Ratio_ClampsToUnitInterval_AndRequiresKnownDuration(double position, double duration, double expected)
    {
        Assert.Equal(expected, ProgressTime.Ratio(position, duration), 6);
    }
}
