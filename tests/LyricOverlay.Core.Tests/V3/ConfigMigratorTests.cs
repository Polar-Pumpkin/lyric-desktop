using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using V2 = LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests.V3;

public sealed class ConfigMigratorTests
{
    private static V2.AppConfig SampleV2() => new()
    {
        CanvasWidth = 1920,
        CanvasHeight = 1040,
        ShowTranslation = true,
        TargetDisplayDeviceName = @"\\.\DISPLAY2",
        AutoStart = true,
        Elements =
        {
            new V2.CoverConfig { Id = "cover-1", Name = "封面", X = 1650, Y = 40, Width = 240, Height = 240 },
            new V2.TitleArtistConfig { Id = "title-artist-1", X = 40, Y = 40, Width = 700, FontSize = 30, FontColor = "#FFEEEEEE" },
            new V2.VerticalLyricsConfig { Id = "vertical-lyrics-1", X = 100, Y = 200, MaxWidth = 900, Height = 500, ShowTranslation = true, FontColor = "#FFEEEEEE" },
            new V2.KaraokeLineConfig
            {
                Id = "karaoke-line-1", X = 960, Y = 900, MaxWidth = 1400, FontSize = 40,
                Alignment = V2.ElementAlignment.Center, FontColor = "#FFEEEEEE",
                KaraokeColor = "#FF33CCFF", KaraokeSweepDirection = V2.KaraokeSweepDirection.FollowAlignment,
            },
            new V2.ProgressConfig
            {
                Id = "progress-1", X = 760, Y = 980, BarWidth = 400,
                ShowElapsedTime = true, ShowRemainingTime = false, ShowTotalTime = true, ShowPercent = false,
            },
            new V2.VolumeConfig { Id = "volume-1", X = 40, Y = 900, Style = V2.RatioDisplayStyle.Ring, RingDiameter = 120, RingThickness = 10, ShowIcon = true, ShowPercent = true },
            new V2.SpectrumConfig { Id = "spectrum-1", X = 560, Y = 600, Width = 800, Height = 200, BarCount = 64, Mirror = true },
        },
    };

    [Fact]
    public void Migrate_MapsEveryElementType()
    {
        var config = ConfigMigrator.Migrate(SampleV2());

        Assert.Equal(3, config.Version);
        var layout = Assert.Single(config.Layouts);
        Assert.Equal("默认", layout.Name);
        Assert.Equal(ConfigMigrator.MigratedThemeId, layout.ThemeId);
        Assert.Equal(DisplayMode.ByDeviceName, layout.Display.Mode);
        Assert.True(config.General.AutoStart);

        Assert.Equal(
            new[] { ElementType.Cover, ElementType.TitleArtist, ElementType.Lyrics, ElementType.Karaoke, ElementType.Progress, ElementType.Volume, ElementType.Spectrum },
            layout.Elements.Select(e => e.Type));

        var cover = layout.Elements[0];
        Assert.Equal(240, cover.Frame.Width);
        Assert.Equal("封面", cover.Name);

        var lyrics = (LyricsProps)layout.Elements[2].Props;
        Assert.Equal(SecondaryLineMode.Translation, lyrics.Secondary);
        Assert.Equal("@text", lyrics.Color);

        var karaoke = (KaraokeProps)layout.Elements[3].Props;
        Assert.Equal("@karaokeFill", karaoke.FillColor);
        Assert.Equal(SweepDirection.Auto, karaoke.Sweep);

        var progress = (ProgressProps)layout.Elements[4].Props;
        Assert.Equal(new[] { PartKind.Elapsed, PartKind.Total }, progress.Parts.Select(p => p.Kind));

        var volume = layout.Elements[5];
        var vp = (VolumeProps)volume.Props;
        Assert.Equal(RatioStyle.Ring, vp.Style);
        Assert.Equal(10, vp.Thickness);
        Assert.Equal(120, volume.Frame.Width);
        Assert.Equal(new[] { PartKind.VolumeIcon, PartKind.VolumePercent }, vp.Parts.Select(p => p.Kind));

        var spectrum = (SpectrumProps)layout.Elements[6].Props;
        Assert.Equal(64, spectrum.BarCount);
        Assert.True(spectrum.Mirror);

        var theme = Assert.Single(config.Themes);
        Assert.Equal("我的主题", theme.Name);
        Assert.Equal("#FFEEEEEE", theme.Tokens["text"]);
        Assert.Equal("#FF33CCFF", theme.Tokens["karaokeFill"]);
    }

    [Fact]
    public void Migrate_PreservesPixelPositionOnSameCanvas()
    {
        var v2 = SampleV2();
        var config = ConfigMigrator.Migrate(v2);
        var elements = config.Layouts[0].Elements;

        for (var i = 0; i < v2.Elements.Count; i++)
        {
            var source = v2.Elements[i];
            var expectedLeft = source is V2.KaraokeLineConfig k ? k.X - 0.5 * k.MaxWidth : source.X;
            var (w, h) = ConfigMigrator.EstimateSize(elements[i]);
            var (left, top) = FrameMath.TopLeft(elements[i].Frame, w, h, 1920, 1040);

            Assert.InRange(Math.Abs(left - expectedLeft), 0, 1);
            Assert.InRange(Math.Abs(top - source.Y), 0, 1);
        }
    }

    [Fact]
    public void Migrate_PicksAnchorsByCanvasRegion()
    {
        var elements = ConfigMigrator.Migrate(SampleV2()).Layouts[0].Elements;

        Assert.Equal(Anchor.TopRight, elements[0].Frame.Anchor);
        Assert.Equal(Anchor.TopLeft, elements[1].Frame.Anchor);
        Assert.Equal(Anchor.Bottom, elements[3].Frame.Anchor);
    }

    [Fact]
    public void Migrate_GlobalTranslationOff_DisablesSecondaryLine()
    {
        var v2 = SampleV2();
        v2.ShowTranslation = false;

        var lyrics = (LyricsProps)ConfigMigrator.Migrate(v2).Layouts[0].Elements[2].Props;

        Assert.Equal(SecondaryLineMode.None, lyrics.Secondary);
    }

    [Fact]
    public void Migrate_UnknownCanvas_UsesFallback()
    {
        var v2 = SampleV2();
        v2.CanvasWidth = 0;
        v2.CanvasHeight = 0;

        var cover = ConfigMigrator.Migrate(v2, (3840, 2160)).Layouts[0].Elements[0];
        var (left, top) = FrameMath.TopLeft(cover.Frame, 240, 240, 3840, 2160);

        Assert.InRange(Math.Abs(left - 1650), 0, 1);
        Assert.InRange(Math.Abs(top - 40), 0, 1);
    }

    [Fact]
    public void LegacyReader_BacksUpOriginalByteForByte()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lyric-migrate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "config.json");
            var json = LyricOverlay.Core.Infrastructure.ConfigJson.Serialize(SampleV2());
            File.WriteAllText(path, json);
            var original = File.ReadAllBytes(path);

            var result = new ConfigStore(path).Load(ConfigMigrator.CreateLegacyReader(path));

            Assert.Null(result.Error);
            Assert.Equal(7, result.Config.ActiveLayout!.Elements.Count);
            Assert.Equal(original, File.ReadAllBytes(Path.Combine(dir, ConfigMigrator.BackupFileName)));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
