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
}
