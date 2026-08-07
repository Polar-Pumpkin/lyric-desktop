using LyricOverlay.Core.Volume;

namespace LyricOverlay.Core.Tests;

public sealed class VolumeStatusTests
{
    [Theory]
    [InlineData(0.0, VolumeIconState.Zero)]
    [InlineData(0.01, VolumeIconState.Low)]
    [InlineData(0.33, VolumeIconState.Low)]
    [InlineData(0.34, VolumeIconState.Mid)]
    [InlineData(0.66, VolumeIconState.Mid)]
    [InlineData(0.67, VolumeIconState.High)]
    [InlineData(0.68, VolumeIconState.High)]
    [InlineData(1.0, VolumeIconState.High)]
    public void IconState_ThresholdsAtZero_33_67(double level, VolumeIconState expected)
    {
        Assert.Equal(expected, VolumeStatus.IconState(new VolumeState(level, false)));
    }

    [Fact]
    public void IconState_Muted_WinsOverLevelBand()
    {
        Assert.Equal(VolumeIconState.Muted, VolumeStatus.IconState(new VolumeState(0.87, true)));
        Assert.Equal(VolumeIconState.Muted, VolumeStatus.IconState(new VolumeState(0, true)));
    }

    [Fact]
    public void Muted_PercentTextAndRatioKeepPreMuteLevel()
    {
        var state = new VolumeState(0.87, true);

        Assert.Equal("87%", VolumeStatus.PercentText(state));
        Assert.Equal(0.87, VolumeStatus.Ratio(state), 4);
    }

    [Theory]
    [InlineData(0.87, "87%")]
    [InlineData(0.5, "50%")]
    [InlineData(0.055, "6%")]
    [InlineData(1.0, "100%")]
    [InlineData(0.0, "0%")]
    public void PercentText_RoundsToWholePercent(double level, string expected)
    {
        Assert.Equal(expected, VolumeStatus.PercentText(new VolumeState(level, false)));
    }

    [Fact]
    public void OutOfRangeLevels_ClampForTextAndRatio()
    {
        Assert.Equal(VolumeIconState.Zero, VolumeStatus.IconState(new VolumeState(-0.5, false)));
        Assert.Equal("0%", VolumeStatus.PercentText(new VolumeState(-0.5, false)));
        Assert.Equal(0, VolumeStatus.Ratio(new VolumeState(-0.5, false)), 4);

        Assert.Equal(VolumeIconState.High, VolumeStatus.IconState(new VolumeState(1.5, false)));
        Assert.Equal("100%", VolumeStatus.PercentText(new VolumeState(1.5, false)));
        Assert.Equal(1, VolumeStatus.Ratio(new VolumeState(1.5, false)), 4);
    }

    [Fact]
    public void Ratio_IsTheLevelInRange()
    {
        Assert.Equal(0.42, VolumeStatus.Ratio(new VolumeState(0.42, false)), 4);
        Assert.Equal(0.42, VolumeStatus.Ratio(new VolumeState(0.42, true)), 4);
    }

    [Fact]
    public void IconGlyph_MapsAllFiveStatesToDistinctGlyphs()
    {
        var glyphs = Enum.GetValues<VolumeIconState>()
            .Select(VolumeStatus.IconGlyph)
            .Distinct()
            .ToList();

        Assert.Equal(5, glyphs.Count);
        Assert.DoesNotContain("", glyphs);
    }

    [Fact]
    public void IconGlyph_EachStateHasItsFixedGlyph()
    {
        Assert.Equal(VolumeStatus.MutedGlyph, VolumeStatus.IconGlyph(VolumeIconState.Muted));
        Assert.Equal(VolumeStatus.ZeroGlyph, VolumeStatus.IconGlyph(VolumeIconState.Zero));
        Assert.Equal(VolumeStatus.LowGlyph, VolumeStatus.IconGlyph(VolumeIconState.Low));
        Assert.Equal(VolumeStatus.MidGlyph, VolumeStatus.IconGlyph(VolumeIconState.Mid));
        Assert.Equal(VolumeStatus.HighGlyph, VolumeStatus.IconGlyph(VolumeIconState.High));
    }

    [Fact]
    public void Calculate_AgreesWithItsParts()
    {
        var display = VolumeStatus.Calculate(new VolumeState(0.87, false));

        Assert.Equal(VolumeStatus.IconGlyph(VolumeStatus.IconState(new VolumeState(0.87, false))), display.IconGlyph);
        Assert.Equal("87%", display.PercentText);
        Assert.Equal(0.87, display.Ratio, 4);
    }
}
