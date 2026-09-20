using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class ElementResizePolicyTests
{
    [Fact]
    public void Cover_BottomRight_GrowsBothDimensions_NoShift()
    {
        var config = new CoverConfig { Width = 220, Height = 220 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 60, 30, 220);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(280, config.Width);
        Assert.Equal(250, config.Height);
    }

    [Fact]
    public void Cover_TopLeft_ShrinksAndShiftsPosition()
    {
        var config = new CoverConfig { Width = 200, Height = 200 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopLeft, -50, -40, 200);

        Assert.Equal(50, shiftX, 4);
        Assert.Equal(40, shiftY, 4);
        Assert.Equal(150, config.Width);
        Assert.Equal(160, config.Height);
    }

    [Fact]
    public void Cover_TopRight_ShiftsOnlyY()
    {
        var config = new CoverConfig { Width = 200, Height = 200 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopRight, 50, -40, 200);

        Assert.Equal(0, shiftX);
        Assert.Equal(40, shiftY, 4);
        Assert.Equal(250, config.Width);
        Assert.Equal(160, config.Height);
    }

    [Fact]
    public void Cover_ClampsToMinimumSize()
    {
        var config = new CoverConfig { Width = 100, Height = 100 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, -1000, -1000, 100);

        Assert.Equal(ElementResizePolicy.MinCoverSize, config.Width);
        Assert.Equal(ElementResizePolicy.MinCoverSize, config.Height);
    }

    [Fact]
    public void Cover_ClampsToMaximumSize()
    {
        var config = new CoverConfig { Width = 100, Height = 100 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100000, 100000, 100);

        Assert.Equal(ElementResizePolicy.MaxCoverSize, config.Width);
        Assert.Equal(ElementResizePolicy.MaxCoverSize, config.Height);
    }

    [Fact]
    public void Cover_WidthZero_FallsBackToDefaultSize()
    {
        var config = new CoverConfig { Width = 0, Height = 0 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 30, 0, 220);

        Assert.Equal(CoverConfig.DefaultCoverSize + 30, config.Width);
        Assert.Equal(CoverConfig.DefaultCoverSize, config.Height);
    }

    [Fact]
    public void Progress_WidthChangesBarWidth_HeightIgnored()
    {
        var config = new ProgressConfig { BarWidth = 400 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 500, 60);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(500, config.BarWidth);
    }

    [Fact]
    public void Progress_LeftCorner_ShiftsX()
    {
        var config = new ProgressConfig { BarWidth = 400 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomLeft, -100, 0, 60);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(300, config.BarWidth);
    }

    [Fact]
    public void Progress_ClampsBarWidthMinimum()
    {
        var config = new ProgressConfig { BarWidth = 400 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, -1000, 0, 60);

        Assert.Equal(ElementResizePolicy.MinBarWidth, config.BarWidth);
    }

    [Fact]
    public void ProgressRing_BottomRight_GrowsDiameter_BarWidthUnchanged()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160, BarWidth = 400 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 40, 40, 160);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(200, config.RingDiameter);
        Assert.Equal(400, config.BarWidth);
    }

    [Fact]
    public void ProgressRing_LeftCorner_ShiftsXWithDiameterDelta()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomLeft, -60, 0, 160);

        Assert.Equal(60, shiftX, 4);
        Assert.Equal(100, config.RingDiameter);
    }

    [Fact]
    public void ProgressRing_TopCorner_ShiftsYWithDiameterDelta()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        var (_, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopRight, 40, 40, 160);

        Assert.Equal(-40, shiftY, 4);
        Assert.Equal(200, config.RingDiameter);
    }

    [Fact]
    public void ProgressRing_ClampsDiameterToBounds()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 1000000, 0, 160);

        Assert.Equal(ElementResizePolicy.MaxRingDiameter, config.RingDiameter);

        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, -1000000, 0, 160);
        Assert.Equal(ElementResizePolicy.MinRingDiameter, config.RingDiameter);
    }

    [Fact]
    public void ProgressRing_HeightDeltaIgnored_DiameterFollowsWidth()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, 500, 160);

        Assert.Equal(160, config.RingDiameter);
    }

    [Fact]
    public void ProgressRing_SwitchBackToBar_WidthChangesBarWidthAgain()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Bar, RingDiameter = 160, BarWidth = 400 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 0, 60);

        Assert.Equal(500, config.BarWidth);
        Assert.Equal(160, config.RingDiameter);
    }

    [Fact]
    public void ProgressNone_Resize_DoesNothing()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.None, BarWidth = 400, RingDiameter = 160 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 50, 60);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(400, config.BarWidth);
        Assert.Equal(160, config.RingDiameter);
    }

    [Fact]
    public void VolumeBar_WidthChangesBarWidth_HeightIgnored()
    {
        var config = new VolumeConfig { BarWidth = 400 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 500, 60);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(500, config.BarWidth);
    }

    [Fact]
    public void VolumeBar_LeftCorner_ShiftsX()
    {
        var config = new VolumeConfig { BarWidth = 400 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomLeft, -100, 0, 60);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(300, config.BarWidth);
    }

    [Fact]
    public void VolumeRing_BottomRight_GrowsDiameter_BarWidthUnchanged()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160, BarWidth = 400 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 40, 40, 160);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(200, config.RingDiameter);
        Assert.Equal(400, config.BarWidth);
    }

    [Fact]
    public void VolumeRing_TopCorner_ShiftsYWithDiameterDelta()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        var (_, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopRight, 40, 40, 160);

        Assert.Equal(-40, shiftY, 4);
        Assert.Equal(200, config.RingDiameter);
    }

    [Fact]
    public void VolumeNone_Resize_DoesNothing()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.None, BarWidth = 400, RingDiameter = 160 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 50, 60);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(400, config.BarWidth);
        Assert.Equal(160, config.RingDiameter);
    }

    [Fact]
    public void VolumeRing_SwitchBackToBar_WidthChangesBarWidthAgain()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.Bar, RingDiameter = 160, BarWidth = 400 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 0, 60);

        Assert.Equal(500, config.BarWidth);
        Assert.Equal(160, config.RingDiameter);
    }

    [Fact]
    public void Lyrics_WidthChangesMaxWidth_HeightResizesViewport()
    {
        var config = new VerticalLyricsConfig { MaxWidth = 1600, FontSize = 28, Height = 560 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 56, 560);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(1700, config.MaxWidth);
        Assert.Equal(616, config.Height);
        Assert.Equal(28, config.FontSize);
    }

    [Fact]
    public void Lyrics_HeightZero_FallsBackToDefaultViewport()
    {
        var config = new VerticalLyricsConfig { MaxWidth = 1600, Height = 0 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, 40, 560);

        Assert.Equal(VerticalLyricsConfig.DefaultViewportHeight + 40, config.Height);
    }

    [Fact]
    public void Lyrics_TopCorner_ShiftsYWithViewportDelta()
    {
        var config = new VerticalLyricsConfig { MaxWidth = 1600, Height = 560 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopLeft, 0, 40, 560);

        Assert.Equal(0, shiftX);
        Assert.Equal(-40, shiftY, 4);
        Assert.Equal(600, config.Height);
    }

    [Fact]
    public void Lyrics_ViewportHeightClampedToBounds()
    {
        var config = new VerticalLyricsConfig { MaxWidth = 1600, Height = 560 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, 1000000, 560);

        Assert.Equal(ElementResizePolicy.MaxViewportHeight, config.Height);

        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, -1000000, 560);
        Assert.Equal(ElementResizePolicy.MinViewportHeight, config.Height);
    }

    [Fact]
    public void Lyrics_LeftCorner_ShiftsX()
    {
        var config = new KaraokeLineConfig { MaxWidth = 800, FontSize = 28 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopLeft, -100, 0, 560);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(700, config.MaxWidth);
    }

    [Fact]
    public void Lyrics_MaxWidthClampedToMinimum()
    {
        var config = new VerticalLyricsConfig { MaxWidth = 800, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, -100000, 0, 560);

        Assert.Equal(ElementResizePolicy.MinMaxWidth, config.MaxWidth);
    }

    [Fact]
    public void Lyrics_FontSizeClampedToMaximum()
    {
        var config = new KaraokeLineConfig { MaxWidth = 800, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, 100000, 560);

        Assert.Equal(ElementResizePolicy.MaxFontSize, config.FontSize);
    }

    [Fact]
    public void Lyrics_FontSizeClampedToMinimum()
    {
        var config = new KaraokeLineConfig { MaxWidth = 800, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, -100000, 560);

        Assert.Equal(ElementResizePolicy.MinFontSize, config.FontSize);
    }

    [Fact]
    public void Lyrics_TopLeft_ShiftsYWithFontDelta()
    {
        var config = new KaraokeLineConfig { MaxWidth = 800, FontSize = 28 };
        var (_, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopLeft, 0, 56, 560);

        Assert.Equal(28 - 30.8, shiftY, 4);
        Assert.Equal(30.8, config.FontSize, 4);
    }

    [Fact]
    public void TitleArtist_HeightScalesFont_WidthResizesRegion()
    {
        var config = new TitleArtistConfig { FontSize = 28, Width = 800 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 200, 20, 40);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(1000, config.Width);
        Assert.Equal(42, config.FontSize, 4);
    }

    [Fact]
    public void TitleArtist_LeftCorner_ShiftsXWithWidthDelta()
    {
        var config = new TitleArtistConfig { FontSize = 28, Width = 800 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopLeft, -100, 0, 40);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(700, config.Width);
    }

    [Fact]
    public void TitleArtist_WidthZero_UsesRenderedWidthAsBaseline()
    {
        var config = new TitleArtistConfig { FontSize = 28, Width = 0 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100, 0, 40, referenceWidth: 300);

        Assert.Equal(0, shiftX);
        Assert.Equal(400, config.Width);
    }

    [Fact]
    public void TitleArtist_WidthClampedToBounds()
    {
        var config = new TitleArtistConfig { FontSize = 28, Width = 800 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 1000000, 0, 40);

        Assert.Equal(ElementResizePolicy.MaxTitleWidth, config.Width);

        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, -1000000, 0, 40);
        Assert.Equal(ElementResizePolicy.MinTitleWidth, config.Width);
    }

    [Fact]
    public void TitleArtist_ZeroReferenceHeight_KeepsFontSize()
    {
        var config = new TitleArtistConfig { FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 0, 50, 0);

        Assert.Equal(28, config.FontSize);
    }

    [Fact]
    public void Spectrum_BottomRight_GrowsBothDimensions_NoShift()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 60, 30, 120);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(540, config.Width);
        Assert.Equal(150, config.Height);
    }

    [Fact]
    public void Spectrum_TopLeft_ShrinksAndShiftsPosition()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.TopLeft, -80, -40, 120);

        Assert.Equal(80, shiftX, 4);
        Assert.Equal(40, shiftY, 4);
        Assert.Equal(400, config.Width);
        Assert.Equal(80, config.Height);
    }

    [Fact]
    public void Spectrum_ClampsWidthToOnePixelPerBar()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120, BarCount = 48, Gap = 2 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, -100000, 0, 120);

        // 48 bars × 1 px + 47 gaps × 2 px = 142
        Assert.Equal(142, config.Width);
    }

    [Fact]
    public void Spectrum_ClampsToAbsoluteSizeBounds()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120, BarCount = 8, Gap = 0 };
        ElementResizePolicy.ApplyResize(config, ResizeHandle.BottomRight, 100000, -100000, 120);

        Assert.Equal(ElementResizePolicy.MaxSpectrumWidth, config.Width);
        Assert.Equal(ElementResizePolicy.MinSpectrumHeight, config.Height);
    }

    [Fact]
    public void Cover_LeftEdge_ChangesWidthOnly()
    {
        var config = new CoverConfig { Width = 220, Height = 220 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.Left, -60, 25, 220);

        Assert.Equal(60, shiftX, 4);
        Assert.Equal(0, shiftY);
        Assert.Equal(160, config.Width);
        Assert.Equal(220, config.Height);
    }

    [Fact]
    public void Cover_TopEdge_ChangesHeightOnly()
    {
        var config = new CoverConfig { Width = 220, Height = 220 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.Top, 30, -40, 220);

        Assert.Equal(0, shiftX);
        Assert.Equal(40, shiftY, 4);
        Assert.Equal(220, config.Width);
        Assert.Equal(180, config.Height);
    }

    [Fact]
    public void Spectrum_BottomEdge_ChangesHeightOnly()
    {
        var config = new SpectrumConfig { Width = 480, Height = 120 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.Bottom, -50, 30, 120);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(480, config.Width);
        Assert.Equal(150, config.Height);
    }

    [Fact]
    public void ProgressRing_TopEdge_GrowsDiameterUpward()
    {
        var config = new ProgressConfig { Style = RatioDisplayStyle.Ring, RingDiameter = 160 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.Top, 0, 40, 160);

        Assert.Equal(0, shiftX);
        Assert.Equal(-40, shiftY, 4);
        Assert.Equal(200, config.RingDiameter);
    }

    [Fact]
    public void Karaoke_BottomEdge_ScalesFont_WidthUnchanged()
    {
        var config = new KaraokeLineConfig { MaxWidth = 800, FontSize = 28 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeHandle.Bottom, 0, 50, 100);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(800, config.MaxWidth);
        Assert.Equal(42, config.FontSize, 4);
    }
}
