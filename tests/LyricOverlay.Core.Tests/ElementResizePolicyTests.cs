using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class ElementResizePolicyTests
{
    [Fact]
    public void Cover_BottomRight_GrowsBothDimensions_NoShift()
    {
        var config = new ElementConfig { Type = ElementTypes.Cover, Width = 220, Height = 220 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 60, 30, 220);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(280, config.Width);
        Assert.Equal(250, config.Height);
    }

    [Fact]
    public void Cover_TopLeft_ShrinksAndShiftsPosition()
    {
        var config = new ElementConfig { Type = ElementTypes.Cover, Width = 200, Height = 200 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.TopLeft, -50, -40, 200);

        Assert.Equal(50, shiftX, 4);
        Assert.Equal(40, shiftY, 4);
        Assert.Equal(150, config.Width);
        Assert.Equal(160, config.Height);
    }

    [Fact]
    public void Cover_TopRight_ShiftsOnlyY()
    {
        var config = new ElementConfig { Type = ElementTypes.Cover, Width = 200, Height = 200 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.TopRight, 50, -40, 200);

        Assert.Equal(0, shiftX);
        Assert.Equal(40, shiftY, 4);
        Assert.Equal(250, config.Width);
        Assert.Equal(160, config.Height);
    }

    [Fact]
    public void Cover_ClampsToMinimumSize()
    {
        var config = new ElementConfig { Type = ElementTypes.Cover, Width = 100, Height = 100 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, -1000, -1000, 100);

        Assert.Equal(ElementResizePolicy.MinCoverSize, config.Width);
        Assert.Equal(ElementResizePolicy.MinCoverSize, config.Height);
    }

    [Fact]
    public void Cover_ClampsToMaximumSize()
    {
        var config = new ElementConfig { Type = ElementTypes.Cover, Width = 100, Height = 100 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 100000, 100000, 100);

        Assert.Equal(ElementResizePolicy.MaxCoverSize, config.Width);
        Assert.Equal(ElementResizePolicy.MaxCoverSize, config.Height);
    }

    [Fact]
    public void Cover_WidthZero_FallsBackToDefaultSize()
    {
        var config = new ElementConfig { Type = ElementTypes.Cover, Width = 0, Height = 0 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 30, 0, 220);

        Assert.Equal(ElementConfig.DefaultCoverSize + 30, config.Width);
        Assert.Equal(ElementConfig.DefaultCoverSize, config.Height);
    }

    [Fact]
    public void Progress_WidthChangesBarWidth_HeightIgnored()
    {
        var config = new ElementConfig { Type = ElementTypes.Progress, BarWidth = 400 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 100, 500, 60);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(500, config.BarWidth);
    }

    [Fact]
    public void Progress_LeftCorner_ShiftsX()
    {
        var config = new ElementConfig { Type = ElementTypes.Progress, BarWidth = 400 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomLeft, -100, 0, 60);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(300, config.BarWidth);
    }

    [Fact]
    public void Progress_ClampsBarWidthMinimum()
    {
        var config = new ElementConfig { Type = ElementTypes.Progress, BarWidth = 400 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, -1000, 0, 60);

        Assert.Equal(ElementResizePolicy.MinBarWidth, config.BarWidth);
    }

    [Fact]
    public void Lyrics_WidthChangesMaxWidth_HeightResizesViewport()
    {
        var config = new ElementConfig { Type = ElementTypes.VerticalLyrics, MaxWidth = 1600, FontSize = 28, Height = 560 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 100, 56, 560);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(1700, config.MaxWidth);
        Assert.Equal(616, config.Height);
        Assert.Equal(28, config.FontSize);
    }

    [Fact]
    public void Lyrics_HeightZero_FallsBackToDefaultViewport()
    {
        var config = new ElementConfig { Type = ElementTypes.VerticalLyrics, MaxWidth = 1600, Height = 0 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 0, 40, 560);

        Assert.Equal(ElementConfig.DefaultViewportHeight + 40, config.Height);
    }

    [Fact]
    public void Lyrics_TopCorner_ShiftsYWithViewportDelta()
    {
        var config = new ElementConfig { Type = ElementTypes.VerticalLyrics, MaxWidth = 1600, Height = 560 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.TopLeft, 0, 40, 560);

        Assert.Equal(0, shiftX);
        Assert.Equal(-40, shiftY, 4);
        Assert.Equal(600, config.Height);
    }

    [Fact]
    public void Lyrics_ViewportHeightClampedToBounds()
    {
        var config = new ElementConfig { Type = ElementTypes.VerticalLyrics, MaxWidth = 1600, Height = 560 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 0, 1000000, 560);

        Assert.Equal(ElementResizePolicy.MaxViewportHeight, config.Height);

        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 0, -1000000, 560);
        Assert.Equal(ElementResizePolicy.MinViewportHeight, config.Height);
    }

    [Fact]
    public void Lyrics_LeftCorner_ShiftsX()
    {
        var config = new ElementConfig { Type = ElementTypes.KaraokeLine, MaxWidth = 800, FontSize = 28 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeCorner.TopLeft, -100, 0, 560);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(700, config.MaxWidth);
    }

    [Fact]
    public void Lyrics_MaxWidthClampedToMinimum()
    {
        var config = new ElementConfig { Type = ElementTypes.VerticalLyrics, MaxWidth = 800, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, -100000, 0, 560);

        Assert.Equal(ElementResizePolicy.MinMaxWidth, config.MaxWidth);
    }

    [Fact]
    public void Lyrics_FontSizeClampedToMaximum()
    {
        var config = new ElementConfig { Type = ElementTypes.KaraokeLine, MaxWidth = 800, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 0, 100000, 560);

        Assert.Equal(ElementResizePolicy.MaxFontSize, config.FontSize);
    }

    [Fact]
    public void Lyrics_FontSizeClampedToMinimum()
    {
        var config = new ElementConfig { Type = ElementTypes.KaraokeLine, MaxWidth = 800, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 0, -100000, 560);

        Assert.Equal(ElementResizePolicy.MinFontSize, config.FontSize);
    }

    [Fact]
    public void Lyrics_TopLeft_ShiftsYWithFontDelta()
    {
        var config = new ElementConfig { Type = ElementTypes.KaraokeLine, MaxWidth = 800, FontSize = 28 };
        var (_, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.TopLeft, 0, 56, 560);

        Assert.Equal(28 - 30.8, shiftY, 4);
        Assert.Equal(30.8, config.FontSize, 4);
    }

    [Fact]
    public void TitleArtist_HeightScalesFont_WidthResizesRegion()
    {
        var config = new ElementConfig { Type = ElementTypes.TitleArtist, FontSize = 28, Width = 800 };
        var (shiftX, shiftY) = ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 200, 20, 40);

        Assert.Equal(0, shiftX);
        Assert.Equal(0, shiftY);
        Assert.Equal(1000, config.Width);
        Assert.Equal(42, config.FontSize, 4);
    }

    [Fact]
    public void TitleArtist_LeftCorner_ShiftsXWithWidthDelta()
    {
        var config = new ElementConfig { Type = ElementTypes.TitleArtist, FontSize = 28, Width = 800 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeCorner.TopLeft, -100, 0, 40);

        Assert.Equal(100, shiftX, 4);
        Assert.Equal(700, config.Width);
    }

    [Fact]
    public void TitleArtist_WidthZero_UsesRenderedWidthAsBaseline()
    {
        var config = new ElementConfig { Type = ElementTypes.TitleArtist, FontSize = 28, Width = 0 };
        var (shiftX, _) = ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 100, 0, 40, referenceWidth: 300);

        Assert.Equal(0, shiftX);
        Assert.Equal(400, config.Width);
    }

    [Fact]
    public void TitleArtist_WidthClampedToBounds()
    {
        var config = new ElementConfig { Type = ElementTypes.TitleArtist, FontSize = 28, Width = 800 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 1000000, 0, 40);

        Assert.Equal(ElementResizePolicy.MaxTitleWidth, config.Width);

        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, -1000000, 0, 40);
        Assert.Equal(ElementResizePolicy.MinTitleWidth, config.Width);
    }

    [Fact]
    public void TitleArtist_ZeroReferenceHeight_KeepsFontSize()
    {
        var config = new ElementConfig { Type = ElementTypes.TitleArtist, FontSize = 28 };
        ElementResizePolicy.ApplyResize(config, ResizeCorner.BottomRight, 0, 50, 0);

        Assert.Equal(28, config.FontSize);
    }
}
