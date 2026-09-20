using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class ElementSizePolicyTests
{
    [Fact]
    public void Spectrum_FillHorizontal_SetsWidthToCanvasSpan()
    {
        var config = new SpectrumConfig { BarCount = 48, Gap = 2, Width = 480 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 1920, 1080);

        Assert.Equal(1920, config.Width);
        Assert.Equal(120, config.Height);
    }

    [Fact]
    public void Spectrum_FillVertical_SetsHeightOnly()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillVertical, 1920, 900);

        Assert.Equal(480, config.Width);
        Assert.Equal(900, config.Height);
    }

    [Fact]
    public void Spectrum_FillBoth_SetsBothDimensions()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillBoth, 1920, 900);

        Assert.Equal(1920, config.Width);
        Assert.Equal(900, config.Height);
    }

    [Fact]
    public void Spectrum_FillVertical_ClampsToMaximumHeight()
    {
        var config = new SpectrumConfig { Height = 120 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillVertical, 1920, 2000);

        Assert.Equal(ElementResizePolicy.MaxSpectrumHeight, config.Height);
    }

    [Fact]
    public void Spectrum_FillHorizontal_ClampsToBarFloor_OnNarrowCanvas()
    {
        // 100 bars at gap 4 need 100 + 99*4 = 496 DIPs; the fill may not shrink below that.
        var config = new SpectrumConfig { BarCount = 100, Gap = 4, Width = 600 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 300, 1080);

        Assert.Equal(496, config.Width);
    }

    [Fact]
    public void Spectrum_FillHorizontal_ClampsToMaximumWidth()
    {
        var config = new SpectrumConfig { Width = 480 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 100000, 1080);

        Assert.Equal(ElementResizePolicy.MaxSpectrumWidth, config.Width);
    }

    [Fact]
    public void VerticalLyrics_FillBoth_SetsMaxWidthAndViewportHeight()
    {
        var config = new VerticalLyricsConfig { MaxWidth = 1600, Height = 560 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillBoth, 1920, 1080);

        Assert.Equal(1920, config.MaxWidth);
        Assert.Equal(1080, config.Height);
    }

    [Fact]
    public void TitleArtist_SupportsHorizontalFillOnly()
    {
        var config = new TitleArtistConfig { Width = 800 };

        Assert.Equal([ElementSizePreset.FillHorizontal], ElementSizePolicy.SupportedPresets(config));
        Assert.False(ElementSizePolicy.IsSupported(config, ElementSizePreset.FillVertical));

        ElementSizePolicy.Apply(config, ElementSizePreset.FillVertical, 1920, 1080);
        Assert.Equal(800, config.Width);

        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 1920, 1080);
        Assert.Equal(1920, config.Width);
    }

    [Fact]
    public void Karaoke_FillHorizontal_WidensMaxWidth()
    {
        var config = new KaraokeLineConfig { MaxWidth = 1600 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 1920, 1080);

        Assert.Equal(1920, config.MaxWidth);
    }

    [Fact]
    public void Progress_BarStyle_FillHorizontal_WidensBar()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Bar, BarWidth = 400 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 1920, 1080);

        Assert.Equal(1920, config.BarWidth);
    }

    [Fact]
    public void Progress_RingStyle_FillVertical_GrowsDiameter()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        ElementSizePolicy.Apply(config, ElementSizePreset.FillVertical, 1920, 1080);

        Assert.Equal(ElementResizePolicy.MaxRingDiameter, config.RingDiameter);
    }

    [Fact]
    public void Progress_NoneStyle_HasNoPresets_AndApplyLeavesConfigUntouched()
    {
        var config = new ProgressConfig
        {
            Style = RatioDisplayStyle.None,
            BarWidth = 400,
            RingDiameter = 160,
        };

        Assert.Empty(ElementSizePolicy.SupportedPresets(config));
        Assert.False(ElementSizePolicy.IsSupported(config, ElementSizePreset.FillBoth));

        ElementSizePolicy.Apply(config, ElementSizePreset.FillBoth, 1920, 1080);
        Assert.Equal(400, config.BarWidth);
        Assert.Equal(160, config.RingDiameter);
    }

    [Fact]
    public void Volume_BarStyle_SupportsHorizontalFill()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.Bar, BarWidth = 400 };
        Assert.Equal([ElementSizePreset.FillHorizontal], ElementSizePolicy.SupportedPresets(config));

        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 1000, 800);
        Assert.Equal(1000, config.BarWidth);
    }

    [Fact]
    public void Cover_StaySquare_UnderEveryPreset()
    {
        var horizontal = new CoverConfig { Width = 220, Height = 220 };
        ElementSizePolicy.Apply(horizontal, ElementSizePreset.FillHorizontal, 600, 400);
        Assert.Equal(600, horizontal.Width);
        Assert.Equal(horizontal.Width, horizontal.Height);

        var clamped = new CoverConfig { Width = 220, Height = 220 };
        ElementSizePolicy.Apply(clamped, ElementSizePreset.FillHorizontal, 1920, 1080);
        Assert.Equal(ElementResizePolicy.MaxCoverSize, clamped.Width);
        Assert.Equal(clamped.Width, clamped.Height);

        var both = new CoverConfig { Width = 220, Height = 220 };
        ElementSizePolicy.Apply(both, ElementSizePreset.FillBoth, 600, 400);
        Assert.Equal(400, both.Width);
        Assert.Equal(400, both.Height);
    }

    [Fact]
    public void BaseConfig_HasNoPresets()
    {
        ElementConfig config = new ElementConfig();

        Assert.Empty(ElementSizePolicy.SupportedPresets(config));
        Assert.False(ElementSizePolicy.IsSupported(config, ElementSizePreset.FillHorizontal));
        ElementSizePolicy.Apply(config, ElementSizePreset.FillHorizontal, 1920, 1080);
    }
}
