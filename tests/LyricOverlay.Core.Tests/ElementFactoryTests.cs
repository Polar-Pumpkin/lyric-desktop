using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class ElementFactoryTests
{
    [Fact]
    public void CreateElement_FirstOfType_GetsSlugSuffixOne()
    {
        var element = ElementFactory.CreateElement(ElementType.VerticalLyrics, Array.Empty<string>(), 1920, 1080);

        Assert.NotNull(element);
        Assert.Equal("vertical-lyrics-1", element!.Id);
    }

    [Fact]
    public void CreateElement_Cover_UsesTypeDefaultsAndAnchor()
    {
        var element = ElementFactory.CreateElement(ElementType.Cover, Array.Empty<string>(), 1920, 1080);

        Assert.NotNull(element);
        var cover = Assert.IsType<CoverConfig>(element);
        Assert.Equal("cover-1", cover.Id);
        Assert.Equal(CoverConfig.DefaultCoverSize, cover.Width);
        Assert.Equal(CoverConfig.DefaultCoverSize, cover.Height);
        Assert.Equal(1920 - CoverConfig.DefaultCoverSize - 40, cover.X, 4);
        Assert.Equal(40, cover.Y, 4);
    }

    [Fact]
    public void CreateElement_AllocatesPastGaps()
    {
        var element = ElementFactory.CreateElement(ElementType.Cover, new[] { "cover-1", "cover-3", "unrelated-9" }, 1920, 1080);

        Assert.Equal("cover-4", element!.Id);
    }

    [Fact]
    public void CreateElement_StaggersSameTypeInstances()
    {
        var first = ElementFactory.CreateElement(ElementType.TitleArtist, Array.Empty<string>(), 1920, 1080);
        var second = ElementFactory.CreateElement(ElementType.TitleArtist, new[] { first!.Id }, 1920, 1080);

        Assert.Equal(first.X + 24, second!.X, 4);
        Assert.Equal(first.Y + 24, second.Y, 4);
    }

    [Fact]
    public void CreateElement_ClampsIntoBounds()
    {
        var element = ElementFactory.CreateElement(ElementType.Cover, new[] { "cover-1", "cover-2", "cover-3" }, 100, 80);

        Assert.True(element!.X >= 0);
        Assert.True(element.Y >= 0);
        Assert.True(element.X <= 99);
        Assert.True(element.Y <= 79);
    }

    [Fact]
    public void CreateElement_Volume_UsesTypeDefaultsAndAnchor()
    {
        var element = ElementFactory.CreateElement(ElementType.Volume, Array.Empty<string>(), 1920, 1080);

        Assert.NotNull(element);
        var volume = Assert.IsType<VolumeConfig>(element);
        Assert.Equal("volume-1", volume.Id);
        Assert.Equal(ElementType.Volume, volume.Kind);
        Assert.Equal(1920 / 2 - RatioDisplayConfig.DefaultBarWidth / 2, volume.X, 4);
        Assert.Equal(1080 * 0.82 + 40, volume.Y, 4);
        Assert.True(volume.ShowIcon);
        Assert.Equal(PieceAnchor.Left, volume.IconAnchor);
        Assert.True(volume.ShowPercent);
        Assert.Equal(PieceAnchor.Top, volume.PercentAnchor);
    }

    [Fact]
    public void CreateElement_Volume_AllocatesPastGaps()
    {
        var element = ElementFactory.CreateElement(ElementType.Volume, new[] { "volume-1", "volume-3" }, 1920, 1080);

        Assert.Equal("volume-4", element!.Id);
    }

    [Fact]
    public void CreateElement_Spectrum_UsesTypeDefaultsAndBottomCenterAnchor()
    {
        var element = ElementFactory.CreateElement(ElementType.Spectrum, Array.Empty<string>(), 1920, 1080);

        Assert.NotNull(element);
        var spectrum = Assert.IsType<SpectrumConfig>(element);
        Assert.Equal("spectrum-1", spectrum.Id);
        Assert.Equal(ElementType.Spectrum, spectrum.Kind);
        Assert.Equal(1920 / 2 - SpectrumConfig.DefaultWidth / 2, spectrum.X, 4);
        Assert.Equal(1080 - SpectrumConfig.DefaultHeight - 20, spectrum.Y, 4);
        Assert.Equal(SpectrumConfig.DefaultBarCount, spectrum.BarCount);
        Assert.Equal(SpectrumGrowth.Up, spectrum.Growth);
        Assert.False(spectrum.Mirror);
        Assert.False(spectrum.UseGradient);
    }

    [Fact]
    public void CreateElement_Spectrum_AllocatesPastGaps()
    {
        var element = ElementFactory.CreateElement(ElementType.Spectrum, new[] { "spectrum-1", "spectrum-2" }, 1920, 1080);

        Assert.Equal("spectrum-3", element!.Id);
    }

    [Fact]
    public void CreateElement_AllTypes_ProduceDefaults()
    {
        foreach (var type in ElementTypeRegistry.All)
        {
            var element = ElementFactory.CreateElement(type, Array.Empty<string>(), 1920, 1080);

            Assert.NotNull(element);
            Assert.Equal(type, element!.Kind);
        }
    }
}
