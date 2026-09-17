using LyricOverlay.Core.Presentation;

namespace LyricOverlay.Core.Tests;

public sealed class SpectrumSampleContentTests
{
    [Fact]
    public void SameTime_IsDeterministic()
    {
        var first = SpectrumSampleContent.Bands(timeSeconds: 1.234, bandCount: 48);
        var second = SpectrumSampleContent.Bands(timeSeconds: 1.234, bandCount: 48);

        Assert.Equal(first, second);
    }

    [Fact]
    public void BandCount_MatchesRequested()
    {
        foreach (var bandCount in new[] { 8, 48, 160 })
        {
            Assert.Equal(bandCount, SpectrumSampleContent.Bands(0.5, bandCount).Length);
        }
    }

    [Fact]
    public void Values_StayInUnitRange()
    {
        for (var t = 0.0; t <= 3.0; t += 0.05)
        {
            var bands = SpectrumSampleContent.Bands(t, bandCount: 48);
            Assert.All(bands, v => Assert.InRange(v, 0f, 1f));
        }
    }

    [Fact]
    public void NotAllZero_AndVariesOverTime()
    {
        var atRest = SpectrumSampleContent.Bands(0.37, bandCount: 48);
        var later = SpectrumSampleContent.Bands(0.87, bandCount: 48);

        Assert.True(atRest.Any(v => v > 0.2f), "sample bands should be lively");
        Assert.NotEqual(atRest, later);
    }
}
