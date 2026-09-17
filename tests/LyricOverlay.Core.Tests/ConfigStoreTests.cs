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
        config.Elements.Add(new TitleArtistConfig
        {
            Id = "el-1",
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
        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal("el-1", title.Id);
        Assert.Equal(ElementType.TitleArtist, title.Kind);
        Assert.False(title.Visible);
        Assert.Equal(123.5, title.X);
        Assert.Equal(456.25, title.Y);
        Assert.Equal(0.7, title.Opacity);
        Assert.Equal("Segoe UI", title.FontFamily);
        Assert.Equal(42, title.FontSize);
        Assert.Equal("#FF112233", title.FontColor);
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
        Assert.Equal(ElementType.TitleArtist, element.Kind);
    }

    [Fact]
    public void Load_WhenTypeMissing_FallsBackToBase()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "visible": false, "opacity": 0.5 } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementType.Unknown, element.Kind);
        Assert.Equal("el-1", element.Id);
        Assert.False(element.Visible);
        Assert.Equal(0.5, element.Opacity);
        Assert.Equal(0, element.X);
        Assert.Equal(0, element.Y);
    }

    [Fact]
    public void Load_WhenTypeNull_FallsBackToBase()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementType.Unknown, element.Kind);
        Assert.Equal("el-1", element.Id);
    }

    [Fact]
    public void Load_WhenUnknownType_KeepsElementButDoesNotRender()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Mystery" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        Assert.Equal(ElementType.Unknown, element.Kind);
        Assert.Equal("el-1", element.Id);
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
              "elements": [ { "id": "el-1", "type": "TitleArtist", "fontFamily": null, "fontColor": null } ]
            }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal("Microsoft YaHei UI", title.FontFamily);
        Assert.Equal("#FFFFFFFF", title.FontColor);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsLyricsElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new VerticalLyricsConfig
        {
            Id = "lyrics-1",
            LineSpacing = 22,
            Alignment = ElementAlignment.Right,
            MaxWidth = 1200,
            ShowTranslation = false,
            CurrentLineScale = 1.3,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var lyrics = Assert.IsType<VerticalLyricsConfig>(element);
        Assert.Equal(ElementType.VerticalLyrics, lyrics.Kind);
        Assert.Equal(22, lyrics.LineSpacing);
        Assert.Equal(ElementAlignment.Right, lyrics.Alignment);
        Assert.Equal(1200, lyrics.MaxWidth);
        Assert.False(lyrics.ShowTranslation);
        Assert.Equal(1.3, lyrics.CurrentLineScale);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsCoverAndProgressElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new CoverConfig
        {
            Id = "cover-1",
            Width = 320,
            Height = 240,
        });
        config.Elements.Add(new ProgressConfig
        {
            Id = "progress-1",
            Style = RatioDisplayStyle.None,
            BarWidth = 600,
        });

        _store.Save(config);
        var loaded = _store.Load();

        Assert.Equal(2, loaded.Elements.Count);
        var cover = Assert.IsType<CoverConfig>(loaded.Elements[0]);
        Assert.Equal(ElementType.Cover, cover.Kind);
        Assert.Equal(320, cover.Width);
        Assert.Equal(240, cover.Height);

        var progress = Assert.IsType<ProgressConfig>(loaded.Elements[1]);
        Assert.Equal(ElementType.Progress, progress.Kind);
        Assert.Equal(RatioDisplayStyle.None, progress.Style);
        Assert.Equal(600, progress.BarWidth);
    }

    [Fact]
    public void Load_WhenSizeFieldsMissing_ZeroMeansTypeDefault()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Cover" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var cover = Assert.IsType<CoverConfig>(element);
        Assert.Equal(0, cover.Width);
        Assert.Equal(0, cover.Height);
    }

    [Fact]
    public void Load_LegacyProgressArchive_RoundTripsFieldNamesAndValues()
    {
        // Archive written before the ratio-display base class extraction: every progress
        // field spelled exactly as the legacy serializer wrote it. The shared-base refactor
        // must keep the JSON contract (field names, values, defaults) byte-compatible.
        File.WriteAllText(_store.Path, """
            {
              "version": 1,
              "elements": [
                {
                  "id": "progress-1",
                  "type": "Progress",
                  "style": "Ring",
                  "showProgressBar": true,
                  "barWidth": 600,
                  "ringDiameter": 240,
                  "ringThickness": 12,
                  "textSpacing": 16,
                  "showElapsedTime": true,
                  "elapsedTimeAnchor": "Left",
                  "showRemainingTime": true,
                  "remainingTimeAnchor": "Right",
                  "showTotalTime": false,
                  "totalTimeAnchor": "Bottom",
                  "showPercent": true,
                  "percentAnchor": "Center"
                }
              ]
            }
            """);

        var loaded = _store.Load();
        _store.Save(loaded);
        var reloaded = _store.Load();

        var progress = Assert.IsType<ProgressConfig>(Assert.Single(reloaded.Elements));
        Assert.Equal(RatioDisplayStyle.Ring, progress.Style);
        Assert.True(progress.ShowProgressBar);
        Assert.Equal(600, progress.BarWidth);
        Assert.Equal(240, progress.RingDiameter);
        Assert.Equal(12, progress.RingThickness);
        Assert.Equal(16, progress.TextSpacing);
        Assert.True(progress.ShowElapsedTime);
        Assert.Equal(PieceAnchor.Left, progress.ElapsedTimeAnchor);
        Assert.True(progress.ShowRemainingTime);
        Assert.Equal(PieceAnchor.Right, progress.RemainingTimeAnchor);
        Assert.False(progress.ShowTotalTime);
        Assert.Equal(PieceAnchor.Bottom, progress.TotalTimeAnchor);
        Assert.True(progress.ShowPercent);
        Assert.Equal(PieceAnchor.Center, progress.PercentAnchor);

        var json = File.ReadAllText(_store.Path);
        Assert.Contains("\"style\": \"Ring\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"showProgressBar\": true", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"barWidth\": 600", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"ringDiameter\": 240", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"ringThickness\": 12", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"textSpacing\": 16", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"elapsedTimeAnchor\": \"Left\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("iconAnchor", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_WhenProgressFieldsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.True(progress.ShowProgressBar);
        Assert.Equal(ProgressConfig.DefaultBarWidth, progress.BarWidth);
        Assert.Equal(ProgressConfig.DefaultTextSpacing, progress.TextSpacing);
    }

    [Fact]
    public void Load_WhenRatioDisplayStyleMissing_UsesBarWithStyleDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "barWidth": 520 } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.Bar, progress.Style);
        Assert.Equal(ProgressConfig.DefaultRingDiameter, progress.RingDiameter);
        Assert.Equal(ProgressConfig.DefaultRingThickness, progress.RingThickness);
        Assert.True(progress.ShowProgressBar);
        Assert.Equal(520, progress.BarWidth);
    }

    [Fact]
    public void Load_LegacyBarWithHiddenProgressBar_MigratesToNoneStyle()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "showProgressBar": false, "barWidth": 520 } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.None, progress.Style);
        Assert.True(progress.ShowProgressBar);
        Assert.Equal(520, progress.BarWidth);
    }

    [Fact]
    public void Load_LegacyRingWithHiddenProgressBar_KeepsRingStyle()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "style": "Ring", "showProgressBar": false } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.Ring, progress.Style);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsTextSpacing()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ProgressConfig { Id = "progress-1", TextSpacing = 16 });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(16, progress.TextSpacing);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsRatioDisplayStyleAndRingFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ProgressConfig
        {
            Id = "progress-1",
            Style = RatioDisplayStyle.Ring,
            RingDiameter = 240,
            RingThickness = 12,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.Ring, progress.Style);
        Assert.Equal(240, progress.RingDiameter);
        Assert.Equal(12, progress.RingThickness);
    }

    [Fact]
    public void Load_WhenRatioDisplayStyleUnknown_FallsBackToBar()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "style": "Zigzag" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.Bar, progress.Style);
    }

    [Fact]
    public void Load_WhenRatioDisplayStyleNull_FallsBackToBar()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "style": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.Bar, progress.Style);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsReservedWavyStyle()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ProgressConfig { Id = "progress-1", Style = RatioDisplayStyle.Wavy });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(RatioDisplayStyle.Wavy, progress.Style);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsTimePieceFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new ProgressConfig
        {
            Id = "progress-1",
            ShowElapsedTime = true,
            ElapsedTimeAnchor = PieceAnchor.Left,
            ShowRemainingTime = true,
            RemainingTimeAnchor = PieceAnchor.Right,
            ShowTotalTime = false,
            TotalTimeAnchor = PieceAnchor.Bottom,
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Center,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.True(progress.ShowElapsedTime);
        Assert.Equal(PieceAnchor.Left, progress.ElapsedTimeAnchor);
        Assert.True(progress.ShowRemainingTime);
        Assert.Equal(PieceAnchor.Right, progress.RemainingTimeAnchor);
        Assert.False(progress.ShowTotalTime);
        Assert.Equal(PieceAnchor.Bottom, progress.TotalTimeAnchor);
        Assert.True(progress.ShowPercent);
        Assert.Equal(PieceAnchor.Center, progress.PercentAnchor);
    }

    [Fact]
    public void Load_WhenTimePieceFieldsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.True(progress.ShowElapsedTime);
        Assert.Equal(PieceAnchor.Top, progress.ElapsedTimeAnchor);
        Assert.False(progress.ShowRemainingTime);
        Assert.Equal(PieceAnchor.Right, progress.RemainingTimeAnchor);
        Assert.True(progress.ShowTotalTime);
        Assert.Equal(PieceAnchor.Top, progress.TotalTimeAnchor);
        Assert.False(progress.ShowPercent);
        Assert.Equal(PieceAnchor.Right, progress.PercentAnchor);
    }

    [Fact]
    public void Load_WhenPieceAnchorUnknown_FallsBackToTop()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "elapsedTimeAnchor": "Diagonal" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(PieceAnchor.Top, progress.ElapsedTimeAnchor);
    }

    [Fact]
    public void Load_WhenPieceAnchorNull_FallsBackToTop()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Progress", "totalTimeAnchor": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var progress = Assert.IsType<ProgressConfig>(element);
        Assert.Equal(PieceAnchor.Top, progress.TotalTimeAnchor);
    }

    [Fact]
    public void Load_WhenAlignmentNull_FallsBackToCenter()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "TitleArtist", "alignment": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal(ElementAlignment.Center, title.Alignment);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsVolumeElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new VolumeConfig
        {
            Id = "volume-1",
            Style = RatioDisplayStyle.Ring,
            BarWidth = 500,
            RingDiameter = 200,
            RingThickness = 12,
            TextSpacing = 10,
            ShowIcon = false,
            IconAnchor = PieceAnchor.Right,
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Center,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var volume = Assert.IsType<VolumeConfig>(element);
        Assert.Equal(ElementType.Volume, volume.Kind);
        Assert.Equal(RatioDisplayStyle.Ring, volume.Style);
        Assert.Equal(500, volume.BarWidth);
        Assert.Equal(200, volume.RingDiameter);
        Assert.Equal(12, volume.RingThickness);
        Assert.Equal(10, volume.TextSpacing);
        Assert.False(volume.ShowIcon);
        Assert.Equal(PieceAnchor.Right, volume.IconAnchor);
        Assert.True(volume.ShowPercent);
        Assert.Equal(PieceAnchor.Center, volume.PercentAnchor);
    }

    [Fact]
    public void Save_WritesOnlyVolumeFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new VolumeConfig { Id = "volume-1", ShowIcon = false });

        _store.Save(config);
        var json = File.ReadAllText(_store.Path);

        Assert.Contains("\"type\": \"Volume\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"showIcon\": false", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"iconAnchor\": \"Left\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("showElapsedTime", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("showProgressBar", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_WhenVolumeStyleUnknown_FallsBackToBar()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Volume", "style": "Zigzag" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var volume = Assert.IsType<VolumeConfig>(element);
        Assert.Equal(RatioDisplayStyle.Bar, volume.Style);
    }

    [Fact]
    public void Load_WhenVolumeFieldsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Volume" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var volume = Assert.IsType<VolumeConfig>(element);
        Assert.Equal(RatioDisplayStyle.Bar, volume.Style);
        Assert.True(volume.ShowIcon);
        Assert.Equal(PieceAnchor.Left, volume.IconAnchor);
        Assert.True(volume.ShowPercent);
        Assert.Equal(PieceAnchor.Top, volume.PercentAnchor);
        Assert.Equal(RatioDisplayConfig.DefaultBarWidth, volume.BarWidth);
        Assert.Equal(RatioDisplayConfig.DefaultRingDiameter, volume.RingDiameter);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsTitleArtistLayout()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new TitleArtistConfig
        {
            Id = "title-1",
            Layout = TitleArtistLayout.ArtistFirst,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal(TitleArtistLayout.ArtistFirst, title.Layout);
    }

    [Fact]
    public void Load_WhenTitleArtistLayoutMissing_UsesTitleFirst()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "TitleArtist" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal(TitleArtistLayout.TitleFirst, title.Layout);
    }

    [Fact]
    public void Load_WhenTitleArtistLayoutNull_FallsBackToTitleFirst()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "TitleArtist", "layout": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal(TitleArtistLayout.TitleFirst, title.Layout);
    }

    [Fact]
    public void Load_WhenTitleArtistLayoutUnknown_FallsBackToTitleFirst()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "TitleArtist", "layout": "SideBySide" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var title = Assert.IsType<TitleArtistConfig>(element);
        Assert.Equal(TitleArtistLayout.TitleFirst, title.Layout);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsKaraokeElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new KaraokeLineConfig
        {
            Id = "karaoke-1",
            KaraokeColor = "#FFFF0000",
            KaraokeRemainingColor = "#FF00FF00",
            KaraokeSweepDirection = KaraokeSweepDirection.RightToLeft,
            MaxWidth = 900,
            FontSize = 64,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var karaoke = Assert.IsType<KaraokeLineConfig>(element);
        Assert.Equal(ElementType.KaraokeLine, karaoke.Kind);
        Assert.Equal("#FFFF0000", karaoke.KaraokeColor);
        Assert.Equal("#FF00FF00", karaoke.KaraokeRemainingColor);
        Assert.Equal(KaraokeSweepDirection.RightToLeft, karaoke.KaraokeSweepDirection);
        Assert.Equal(900, karaoke.MaxWidth);
        Assert.Equal(64, karaoke.FontSize);
    }

    [Fact]
    public void Load_WhenKaraokeFieldsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "KaraokeLine" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var karaoke = Assert.IsType<KaraokeLineConfig>(element);
        Assert.Equal(KaraokeLineConfig.DefaultKaraokeColor, karaoke.KaraokeColor);
        Assert.Equal(KaraokeLineConfig.DefaultKaraokeRemainingColor, karaoke.KaraokeRemainingColor);
        Assert.Equal(KaraokeSweepDirection.FollowAlignment, karaoke.KaraokeSweepDirection);
    }

    [Fact]
    public void Load_WhenKaraokeColorsNull_FallsBackToDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "KaraokeLine", "karaokeColor": null, "karaokeRemainingColor": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var karaoke = Assert.IsType<KaraokeLineConfig>(element);
        Assert.Equal(KaraokeLineConfig.DefaultKaraokeColor, karaoke.KaraokeColor);
        Assert.Equal(KaraokeLineConfig.DefaultKaraokeRemainingColor, karaoke.KaraokeRemainingColor);
    }

    [Fact]
    public void Load_WhenKaraokeSweepDirectionNull_FallsBackToFollowAlignment()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "KaraokeLine", "karaokeSweepDirection": null } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var karaoke = Assert.IsType<KaraokeLineConfig>(element);
        Assert.Equal(KaraokeSweepDirection.FollowAlignment, karaoke.KaraokeSweepDirection);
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
    public void SaveThenLoad_RoundTripsElementShadowSetting()
    {
        var config = AppConfig.CreateDefault();
        config.ShowElementShadow = false;

        _store.Save(config);

        Assert.False(_store.Load().ShowElementShadow);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsElementOutlineSettings()
    {
        var config = AppConfig.CreateDefault();
        config.ShowElementOutline = false;
        config.ElementOutlineColor = "#FF112233";
        config.ElementOutlineThickness = 3.5;

        _store.Save(config);
        var loaded = _store.Load();

        Assert.False(loaded.ShowElementOutline);
        Assert.Equal("#FF112233", loaded.ElementOutlineColor);
        Assert.Equal(3.5, loaded.ElementOutlineThickness);
    }

    [Fact]
    public void Load_WhenGlobalSettingsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """{ "version": 1, "elements": [] }""");

        var config = _store.Load();

        Assert.Equal("", config.TargetDisplayDeviceName);
        Assert.True(config.ShowTranslation);
        Assert.True(config.ShowElementShadow);
        Assert.True(config.ShowElementOutline);
        Assert.Equal("#FF000000", config.ElementOutlineColor);
        Assert.Equal(2, config.ElementOutlineThickness);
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

    [Fact]
    public void Load_LegacyFlatFile_DispatchesOnTypeFieldPosition()
    {
        File.WriteAllText(_store.Path, """
            {
              "elements": [ { "id": "el-1", "type": "VerticalLyrics", "lineSpacing": 20, "currentLineScale": 1.4 } ]
            }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var lyrics = Assert.IsType<VerticalLyricsConfig>(element);
        Assert.Equal("el-1", lyrics.Id);
        Assert.Equal(20, lyrics.LineSpacing);
        Assert.Equal(1.4, lyrics.CurrentLineScale);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsSpectrumElementFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new SpectrumConfig
        {
            Id = "spectrum-1",
            Width = 640,
            Height = 140,
            BarCount = 64,
            Gap = 4,
            BarRadius = 3,
            MinBarHeight = 4,
            Growth = SpectrumGrowth.Left,
            Mirror = true,
            BaseColor = "#FF112233",
            UseGradient = true,
            GradientColor = "#FF445566",
            Smoothing = 0.7,
            Sensitivity = 2.5,
            Fps = 30,
        });

        _store.Save(config);
        var element = Assert.Single(_store.Load().Elements);

        var spectrum = Assert.IsType<SpectrumConfig>(element);
        Assert.Equal(ElementType.Spectrum, spectrum.Kind);
        Assert.Equal(640, spectrum.Width);
        Assert.Equal(140, spectrum.Height);
        Assert.Equal(64, spectrum.BarCount);
        Assert.Equal(4, spectrum.Gap);
        Assert.Equal(3, spectrum.BarRadius);
        Assert.Equal(4, spectrum.MinBarHeight);
        Assert.Equal(SpectrumGrowth.Left, spectrum.Growth);
        Assert.True(spectrum.Mirror);
        Assert.Equal("#FF112233", spectrum.BaseColor);
        Assert.True(spectrum.UseGradient);
        Assert.Equal("#FF445566", spectrum.GradientColor);
        Assert.Equal(0.7, spectrum.Smoothing);
        Assert.Equal(2.5, spectrum.Sensitivity);
        Assert.Equal(30, spectrum.Fps);
    }

    [Fact]
    public void Save_WritesOnlySpectrumFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new SpectrumConfig { Id = "spectrum-1" });

        _store.Save(config);
        var json = File.ReadAllText(_store.Path);

        Assert.Contains("\"type\": \"Spectrum\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"barCount\": 48", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fontSize", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("barWidth", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("karaokeColor", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_WhenSpectrumFieldsMissing_UsesDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Spectrum" } ] }
            """);

        var element = Assert.Single(_store.Load().Elements);

        var spectrum = Assert.IsType<SpectrumConfig>(element);
        Assert.Equal(SpectrumConfig.DefaultWidth, spectrum.Width);
        Assert.Equal(SpectrumConfig.DefaultHeight, spectrum.Height);
        Assert.Equal(SpectrumConfig.DefaultBarCount, spectrum.BarCount);
        Assert.Equal(SpectrumGrowth.Up, spectrum.Growth);
        Assert.False(spectrum.Mirror);
        Assert.False(spectrum.UseGradient);
        Assert.Equal(SpectrumConfig.DefaultSensitivity, spectrum.Sensitivity);
        Assert.Equal(SpectrumConfig.DefaultFps, spectrum.Fps);
    }

    [Fact]
    public void Load_WhenSpectrumGrowthUnknown_FallsBackToUp()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Spectrum", "growth": "Diagonal" } ] }
            """);

        var spectrum = Assert.IsType<SpectrumConfig>(Assert.Single(_store.Load().Elements));

        Assert.Equal(SpectrumGrowth.Up, spectrum.Growth);
    }

    [Fact]
    public void Load_WhenSpectrumColorsNull_FallsBackToDefaults()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Spectrum", "baseColor": null, "gradientColor": null } ] }
            """);

        var spectrum = Assert.IsType<SpectrumConfig>(Assert.Single(_store.Load().Elements));

        Assert.Equal(SpectrumConfig.DefaultBaseColor, spectrum.BaseColor);
        Assert.Equal(SpectrumConfig.DefaultGradientColor, spectrum.GradientColor);
    }

    [Fact]
    public void Load_WhenSpectrumFpsInvalid_FallsBackToDefault()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Spectrum", "fps": 90 } ] }
            """);

        var spectrum = Assert.IsType<SpectrumConfig>(Assert.Single(_store.Load().Elements));

        Assert.Equal(SpectrumConfig.DefaultFps, spectrum.Fps);
    }

    [Fact]
    public void Load_WhenSpectrumBarCountOutOfRange_Clamps()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Spectrum", "barCount": 9999 } ] }
            """);

        var spectrum = Assert.IsType<SpectrumConfig>(Assert.Single(_store.Load().Elements));

        Assert.Equal(SpectrumConfig.MaxBarCount, spectrum.BarCount);
    }

    [Fact]
    public void Save_WritesOnlyTheConcreteTypesFields()
    {
        var config = AppConfig.CreateDefault();
        config.Elements.Add(new CoverConfig { Id = "cover-1", Width = 220, Height = 220 });

        _store.Save(config);
        var json = File.ReadAllText(_store.Path);

        Assert.Contains("\"type\": \"Cover\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"width\": 220", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"height\": 220", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fontSize", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("karaokeColor", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("barWidth", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lineSpacing", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Save_RoundTripsBaseFallbackElement()
    {
        File.WriteAllText(_store.Path, """
            { "elements": [ { "id": "el-1", "type": "Mystery", "x": 10 } ] }
            """);
        var loaded = _store.Load();

        _store.Save(loaded);
        var reloaded = _store.Load();

        var element = Assert.Single(reloaded.Elements);
        Assert.Equal(ElementType.Unknown, element.Kind);
        Assert.Equal("el-1", element.Id);
        Assert.Equal(10, element.X);
    }
}
