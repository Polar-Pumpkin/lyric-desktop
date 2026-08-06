using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class ElementFactoryTests
{
    [Fact]
    public void CreateElement_FirstOfType_GetsSlugSuffixOne()
    {
        var element = ElementFactory.CreateElement(ElementTypes.VerticalLyrics, Array.Empty<string>(), 1920, 1080);

        Assert.NotNull(element);
        Assert.Equal("vertical-lyrics-1", element!.Id);
    }

    [Fact]
    public void CreateElement_Cover_UsesTypeDefaultsAndAnchor()
    {
        var element = ElementFactory.CreateElement(ElementTypes.Cover, Array.Empty<string>(), 1920, 1080);

        Assert.NotNull(element);
        Assert.Equal("cover-1", element!.Id);
        Assert.Equal(ElementConfig.DefaultCoverSize, element.Width);
        Assert.Equal(ElementConfig.DefaultCoverSize, element.Height);
        Assert.Equal(1920 - ElementConfig.DefaultCoverSize - 40, element.X, 4);
        Assert.Equal(40, element.Y, 4);
    }

    [Fact]
    public void CreateElement_AllocatesPastGaps()
    {
        var element = ElementFactory.CreateElement(ElementTypes.Cover, new[] { "cover-1", "cover-3", "unrelated-9" }, 1920, 1080);

        Assert.Equal("cover-4", element!.Id);
    }

    [Fact]
    public void CreateElement_StaggersSameTypeInstances()
    {
        var first = ElementFactory.CreateElement(ElementTypes.TitleArtist, Array.Empty<string>(), 1920, 1080);
        var second = ElementFactory.CreateElement(ElementTypes.TitleArtist, new[] { first!.Id }, 1920, 1080);

        Assert.Equal(first.X + 24, second!.X, 4);
        Assert.Equal(first.Y + 24, second.Y, 4);
    }

    [Fact]
    public void CreateElement_ClampsIntoBounds()
    {
        var element = ElementFactory.CreateElement(ElementTypes.Cover, new[] { "cover-1", "cover-2", "cover-3" }, 100, 80);

        Assert.True(element!.X >= 0);
        Assert.True(element.Y >= 0);
        Assert.True(element.X <= 99);
        Assert.True(element.Y <= 79);
    }

    [Fact]
    public void CreateElement_UnknownType_ReturnsNull()
    {
        Assert.Null(ElementFactory.CreateElement("Martian", Array.Empty<string>(), 1920, 1080));
    }
}
