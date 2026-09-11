using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.Tests;

public sealed class ConfigJsonTests
{
    [Fact]
    public void CloneElement_PreservesConcreteTypeAndFields()
    {
        var source = new KaraokeLineConfig
        {
            Id = "karaoke-line-2",
            Name = "顶部卡拉OK",
            X = 120,
            Y = 80,
            FontSize = 42,
            KaraokeColor = "#FF112233",
            KaraokeSweepDirection = KaraokeSweepDirection.CenterOut,
        };

        var clone = Assert.IsType<KaraokeLineConfig>(ConfigJson.CloneElement(source));

        Assert.Equal(source.Id, clone.Id);
        Assert.Equal(source.Name, clone.Name);
        Assert.Equal(source.X, clone.X);
        Assert.Equal(source.Y, clone.Y);
        Assert.Equal(source.FontSize, clone.FontSize);
        Assert.Equal(source.KaraokeColor, clone.KaraokeColor);
        Assert.Equal(source.KaraokeSweepDirection, clone.KaraokeSweepDirection);
    }

    [Fact]
    public void CloneElement_IsDeeplyDetached()
    {
        var source = new CoverConfig { Id = "cover-1", X = 5 };
        var clone = (CoverConfig)ConfigJson.CloneElement(source);

        clone.X = 999;

        Assert.Equal(5, source.X);
    }

    [Fact]
    public void SerializeRoundTrip_PreservesNameAndElements()
    {
        var config = new AppConfig
        {
            CanvasWidth = 1920,
            CanvasHeight = 1080,
            Elements =
            {
                new TitleArtistConfig { Id = "title-artist-1", Name = "主标题", FontSize = 30 },
                new VolumeConfig { Id = "volume-1", Style = RatioDisplayStyle.Ring },
            },
        };

        var restored = ConfigJson.Deserialize(ConfigJson.Serialize(config))!;

        Assert.Equal("主标题", Assert.IsType<TitleArtistConfig>(restored.Elements[0]).Name);
        Assert.Equal(RatioDisplayStyle.Ring, Assert.IsType<VolumeConfig>(restored.Elements[1]).Style);
    }

    [Fact]
    public void Deserialize_MissingName_FallsBackToEmpty()
    {
        const string json = """
            { "Version": 1, "Elements": [ { "Type": "Cover", "Id": "cover-1" } ] }
            """;

        var config = ConfigJson.Deserialize(json)!;

        Assert.Equal("", Assert.IsType<CoverConfig>(config.Elements[0]).Name);
    }
}
