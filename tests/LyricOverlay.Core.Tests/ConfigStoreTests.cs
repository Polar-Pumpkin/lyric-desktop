using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

public sealed class ConfigStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-overlay-tests", Guid.NewGuid().ToString("N"));
    private readonly ConfigStore _store;

    public ConfigStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new ConfigStore(Path.Combine(_dir, "config.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsDefaults()
    {
        var config = _store.Load();

        Assert.Equal(AppConfig.CurrentVersion, config.Version);
        Assert.Empty(config.Elements);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ElementConfig
        {
            Id = "el-1",
            Type = ElementType.TitleArtist,
            Visible = false,
            X = 123.5,
            Y = 456.25,
            Opacity = 0.7,
            FontFamily = "Segoe UI",
            FontSize = 42,
            FontColor = "#FF112233",
        });

        _store.Save(config);
        var loaded = _store.Load();

        Assert.Equal(config.Version, loaded.Version);
        var element = Assert.Single(loaded.Elements);
        Assert.Equal("el-1", element.Id);
        Assert.Equal(ElementType.TitleArtist, element.Type);
        Assert.False(element.Visible);
        Assert.Equal(123.5, element.X);
        Assert.Equal(456.25, element.Y);
        Assert.Equal(0.7, element.Opacity);
        Assert.Equal("Segoe UI", element.FontFamily);
        Assert.Equal(42, element.FontSize);
        Assert.Equal("#FF112233", element.FontColor);
    }

    [Fact]
    public void Load_WhenJsonCorrupt_ReturnsDefaults()
    {
        File.WriteAllText(_store.Path, "{ not valid json !!!");

        var config = _store.Load();

        Assert.Equal(AppConfig.CurrentVersion, config.Version);
        Assert.Empty(config.Elements);
    }

    [Fact]
    public void Load_ToleratesUnknownFields()
    {
        File.WriteAllText(_store.Path, """
            {
              "version": 1,
              "unknownField": 42,
              "elements": [
                { "id": "el-1", "type": "TitleArtist", "surprise": true }
              ]
            }
            """);

        var config = _store.Load();

        var element = Assert.Single(config.Elements);
        Assert.Equal("el-1", element.Id);
        Assert.Equal(ElementType.TitleArtist, element.Type);
    }

    [Fact]
    public void Load_WhenFieldsMissing_KeepsPropertyDefaults()
    {
        File.WriteAllText(_store.Path, """
            {
              "elements": [ { "id": "el-1" } ]
            }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementType.TitleArtist, element.Type);
        Assert.True(element.Visible);
        Assert.Equal(1.0, element.Opacity);
        Assert.Equal(28, element.FontSize);
    }

    [Fact]
    public void Load_WhenElementsNull_TreatsAsEmptyList()
    {
        File.WriteAllText(_store.Path, """
            { "version": 1, "elements": null }
            """);

        var config = _store.Load();

        Assert.Equal(AppConfig.CurrentVersion, config.Version);
        Assert.Empty(config.Elements);
    }

    [Fact]
    public void Load_WhenNullableFieldsNull_FallsBackToDefaults()
    {
        File.WriteAllText(_store.Path, """
            {
              "elements": [ { "id": "el-1", "fontFamily": null, "fontColor": null } ]
            }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal("Microsoft YaHei UI", element.FontFamily);
        Assert.Equal("#FFFFFFFF", element.FontColor);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsLyricsElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ElementConfig
        {
            Id = "lyrics-1",
            Type = ElementType.VerticalLyrics,
            LineSpacing = 22,
            Alignment = ElementAlignment.Right,
            MaxWidth = 1200,
            ShowTranslation = false,
            CurrentLineScale = 1.3,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementType.VerticalLyrics, element.Type);
        Assert.Equal(22, element.LineSpacing);
        Assert.Equal(ElementAlignment.Right, element.Alignment);
        Assert.Equal(1200, element.MaxWidth);
        Assert.False(element.ShowTranslation);
        Assert.Equal(1.3, element.CurrentLineScale);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsCoverAndProgressElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ElementConfig
        {
            Id = "cover-1",
            Type = ElementType.Cover,
            Width = 320,
            Height = 240,
        });
        config.Elements.Add(new ElementConfig
        {
            Id = "progress-1",
            Type = ElementType.Progress,
            ShowProgressBar = false,
            BarWidth = 600,
        });

        _store.Save(config);
        var loaded = _store.Load();

        Assert.Equal(2, loaded.Elements.Count);
        var cover = loaded.Elements[0];
        Assert.Equal(ElementType.Cover, cover.Type);
        Assert.Equal(320, cover.Width);
        Assert.Equal(240, cover.Height);

        var progress = loaded.Elements[1];
        Assert.Equal(ElementType.Progress, progress.Type);
        Assert.False(progress.ShowProgressBar);
        Assert.Equal(600, progress.BarWidth);
    }

    [Fact]
    public void Load_WhenSizeFieldsMissing_ZeroMeansTypeDefault()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Cover" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(0, element.Width);
        Assert.Equal(0, element.Height);
        Assert.True(element.ShowProgressBar);
        Assert.Equal(400, element.BarWidth);
    }

    [Fact]
    public void Load_WhenAlignmentNull_FallsBackToCenter()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "alignment": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementAlignment.Center, element.Alignment);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsKaraokeElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ElementConfig
        {
            Id = "karaoke-1",
            Type = ElementType.KaraokeLine,
            KaraokeColor = "#FFFF0000",
            KaraokeRemainingColor = "#FF00FF00",
            MaxWidth = 900,
            FontSize = 64,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementType.KaraokeLine, element.Type);
        Assert.Equal("#FFFF0000", element.KaraokeColor);
        Assert.Equal("#FF00FF00", element.KaraokeRemainingColor);
        Assert.Equal(900, element.MaxWidth);
        Assert.Equal(64, element.FontSize);
    }

    [Fact]
    public void Load_WhenKaraokeFieldsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "KaraokeLine" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementConfig.DefaultKaraokeColor, element.KaraokeColor);
        Assert.Equal(ElementConfig.DefaultKaraokeRemainingColor, element.KaraokeRemainingColor);
    }

    [Fact]
    public void Load_WhenKaraokeColorsNull_FallsBackToDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "karaokeColor": null, "karaokeRemainingColor": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementConfig.DefaultKaraokeColor, element.KaraokeColor);
        Assert.Equal(ElementConfig.DefaultKaraokeRemainingColor, element.KaraokeRemainingColor);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsGlobalSettings()
    {
        var config = AppConfig.CreateDefault();
        config.TargetDisplayDeviceName = @"\\.\DISPLAY2";
        config.ShowTranslation = false;
        config.AutoStart = true;

        _store.Save(config);
        var loaded = _store.Load();

        Assert.Equal(@"\\.\DISPLAY2", loaded.TargetDisplayDeviceName);
        Assert.False(loaded.ShowTranslation);
        Assert.True(loaded.AutoStart);
    }

    [Fact]
    public void Load_WhenGlobalSettingsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """{ "version": 1, "elements": [] }""");

        var config = _store.Load();

        Assert.Equal("", config.TargetDisplayDeviceName);
        Assert.True(config.ShowTranslation);
        Assert.False(config.AutoStart);
        Assert.False(config.Seeded);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsSeededFlag()
    {
        var config = AppConfig.CreateDefault();
        config.Seeded = true;

        _store.Save(config);

        Assert.True(_store.Load().Seeded);
    }

    [Fact]
    public void Load_WhenSeededAndEmptyElements_KeepsEmptyList()
    {
        File.WriteAllText(_store.Path, """{ "version": 1, "seeded": true, "elements": [] }""");

        Assert.Empty(_store.Load().Elements);
    }
}
