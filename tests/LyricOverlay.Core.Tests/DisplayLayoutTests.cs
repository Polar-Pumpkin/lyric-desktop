using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class DisplayLayoutTests
{
    [Fact]
    public void MigratePosition_ScalesProportionally()
    {
        var (x, y) = DisplayLayout.MigratePosition(
            100, 50, 0, 0,
            oldWidth: 1000, oldHeight: 800,
            newWidth: 2000, newHeight: 1600);

        Assert.Equal(200, x, 4);
        Assert.Equal(100, y, 4);
    }

    [Fact]
    public void MigratePosition_SameSize_KeepsPosition()
    {
        var (x, y) = DisplayLayout.MigratePosition(
            123.5, 456.25, 0, 0,
            1920, 1080,
            1920, 1080);

        Assert.Equal(123.5, x, 4);
        Assert.Equal(456.25, y, 4);
    }

    [Fact]
    public void MigratePosition_SmallerScreen_ClampsIntoBounds()
    {
        var (x, y) = DisplayLayout.MigratePosition(
            1800, 1000, 200, 150,
            1920, 1080,
            1280, 720);

        Assert.Equal(1080, x, 4);
        Assert.Equal(570, y, 4);
    }

    [Fact]
    public void MigratePosition_ElementLargerThanScreen_ClampsToZero()
    {
        var (x, y) = DisplayLayout.MigratePosition(
            100, 100, 3000, 2000,
            1920, 1080,
            1280, 720);

        Assert.Equal(0, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void MigratePosition_NegativeOldSize_FallsBackToOrigin()
    {
        var (x, y) = DisplayLayout.MigratePosition(
            100, 100, 0, 0,
            0, 0,
            1280, 720);

        Assert.Equal(0, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void PresetAnchor_Unanchored_CornersKeepMargin()
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.TopLeft, 1920, 1080, 300, 200, anchored: false, anchorFraction: 0);

        Assert.Equal(DisplayLayout.PresetMargin, x, 4);
        Assert.Equal(DisplayLayout.PresetMargin, y, 4);

        (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.BottomRight, 1920, 1080, 300, 200, anchored: false, anchorFraction: 0);

        Assert.Equal(1920 - DisplayLayout.PresetMargin - 300, x, 4);
        Assert.Equal(1080 - DisplayLayout.PresetMargin - 200, y, 4);
    }

    [Fact]
    public void PresetAnchor_Unanchored_CenterCentersElement()
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.Center, 1920, 1080, 300, 200, anchored: false, anchorFraction: 0);

        Assert.Equal((1920 - 300) / 2, x, 4);
        Assert.Equal((1080 - 200) / 2, y, 4);
    }

    [Fact]
    public void PresetAnchor_AnchoredCenter_CenterColumnPutsAnchorAtCenter()
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.Center, 1920, 1080, 300, 200, anchored: true, anchorFraction: 0.5);

        Assert.Equal(960, x, 4);
        Assert.Equal((1080 - 200) / 2, y, 4);
    }

    [Fact]
    public void PresetAnchor_AnchoredCenter_RightColumnKeepsRightEdgeClear()
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.TopRight, 1920, 1080, 300, 200, anchored: true, anchorFraction: 0.5);

        Assert.Equal(1920 - DisplayLayout.PresetMargin - 150, x, 4);
        Assert.Equal(DisplayLayout.PresetMargin, y, 4);
    }

    [Fact]
    public void PresetAnchor_AnchoredLeft_LeftColumnKeepsLeftEdgeClear()
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.TopLeft, 1920, 1080, 300, 200, anchored: true, anchorFraction: 0);

        Assert.Equal(DisplayLayout.PresetMargin, x, 4);
        Assert.Equal(DisplayLayout.PresetMargin, y, 4);
    }

    [Fact]
    public void PresetAnchor_BottomCenter_KeepsBottomMargin()
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            PresetPosition.BottomCenter, 1920, 1080, 300, 200, anchored: false, anchorFraction: 0);

        Assert.Equal((1920 - 300) / 2, x, 4);
        Assert.Equal(1080 - DisplayLayout.PresetMargin - 200, y, 4);
    }

    [Fact]
    public void MigrateElements_SpectrumBoxStaysOnScreenViaSizeHint()
    {
        var spectrum = new SpectrumConfig { X = 1400, Y = 900, Width = 480, Height = 120 };

        DisplayLayout.MigrateElements(new ElementConfig[] { spectrum }, 1920, 1080, 1280, 720);

        // The configured box size constrains the migration clamp: nothing flies off-screen.
        Assert.InRange(spectrum.X, 0, 1280 - 480);
        Assert.InRange(spectrum.Y, 0, 720 - 120);
    }
}
