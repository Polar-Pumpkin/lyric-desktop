using System.Text.Json;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Layout;
using V2 = LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Config;

/// <summary>
/// Converts a v2 config (flat element list in canvas pixels) into v3: one 「默认」 layout with
/// anchor-relative frames, Parts lists, and a 「我的主题」 theme holding the most common colors/fonts.
/// </summary>
public static class ConfigMigrator
{
    public const string MigratedThemeId = "migrated";
    public const string MigratedThemeName = "我的主题";
    public const string BackupFileName = "config.v2.bak.json";

    /// <summary>Fallback canvas when the v2 file never recorded one.</summary>
    public static readonly (double Width, double Height) DefaultCanvas = (1920, 1040);

    /// <summary>
    /// A legacy reader for <see cref="ConfigStore.Load"/>: copies the original file to
    /// <see cref="BackupFileName"/> next to it, then migrates.
    /// </summary>
    public static Func<string, AppConfig?> CreateLegacyReader(string configPath, (double Width, double Height)? canvas = null)
        => json =>
        {
            var v2 = ParseV2(json);
            var backup = Path.Combine(Path.GetDirectoryName(configPath) ?? ".", BackupFileName);
            if (!File.Exists(backup))
            {
                File.Copy(configPath, backup);
            }

            return Migrate(v2, canvas);
        };

    public static V2.AppConfig ParseV2(string json)
    {
        var v2 = JsonSerializer.Deserialize<V2.AppConfig>(json, JsonDefaults.Options)
            ?? throw new JsonException("旧版配置为空");
        V2.ConfigStore.Normalize(v2);
        return v2;
    }

    public static AppConfig Migrate(V2.AppConfig v2, (double Width, double Height)? fallbackCanvas = null)
    {
        var canvas = v2.CanvasWidth > 0 && v2.CanvasHeight > 0
            ? (v2.CanvasWidth, v2.CanvasHeight)
            : fallbackCanvas ?? DefaultCanvas;

        var theme = BuildTheme(v2.Elements);
        var layout = new LayoutScheme
        {
            Id = DefaultConfig.DefaultLayoutId,
            Name = "默认",
            ThemeId = theme.Id,
            DesignHeight = canvas.Item2,
            Display = string.IsNullOrWhiteSpace(v2.TargetDisplayDeviceName)
                ? new DisplayPolicy()
                : new DisplayPolicy { Mode = DisplayMode.ByDeviceName, DeviceName = v2.TargetDisplayDeviceName },
        };

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in v2.Elements)
        {
            var element = MigrateElement(source, v2, theme, canvas);
            if (element is null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(element.Id) || ids.Contains(element.Id))
            {
                element.Id = ElementCatalog.AllocateId(element.Type, ids);
            }

            ids.Add(element.Id);
            layout.Elements.Add(element);
        }

        var config = new AppConfig
        {
            ActiveLayoutId = layout.Id,
            Layouts = { layout },
            Themes = { theme },
            Connection = new ConnectionConfig
            {
                Mode = v2.YesPlayMusicMode switch
                {
                    Playback.YesPlayMusicMode.Legacy => ConnectionMode.LegacyApi,
                    Playback.YesPlayMusicMode.Mcp => ConnectionMode.Mcp,
                    _ => ConnectionMode.Auto,
                },
                McpPort = v2.YesPlayMusicMcpPort,
                McpToken = v2.YesPlayMusicMcpToken ?? "",
            },
            Dynamics = new DynamicsConfig
            {
                Enabled = v2.Dynamics.Enabled,
                Intensity = v2.Dynamics.Intensity,
                BreathWeight = v2.Dynamics.BreathWeight,
                PulseWeight = v2.Dynamics.PulseWeight,
            },
            General = new GeneralConfig
            {
                AutoStart = v2.AutoStart,
                ShowShadow = v2.ShowElementShadow,
                ShowOutline = v2.ShowElementOutline,
                OutlineColor = v2.ElementOutlineColor,
                OutlineThickness = v2.ElementOutlineThickness,
            },
        };
        return ConfigNormalizer.Normalize(config);
    }

    /// <summary>
    /// Rendered size used to pick and resolve the anchor. Auto-height types estimate their
    /// height from font metrics; the overlay re-measures, so the estimate only affects
    /// elements anchored to the middle or bottom row.
    /// </summary>
    public static (double Width, double Height) EstimateSize(Element element)
    {
        var h = element.Frame.Height;
        if (ElementCatalog.AutoHeight(element.Type) || h <= 0)
        {
            const double lineHeight = 1.35;
            h = element.Props switch
            {
                TitleArtistProps t => t.FontSize * lineHeight * (1 + t.ArtistScale),
                KaraokeProps k => k.FontSize * lineHeight * (k.Secondary == SecondaryLineMode.None ? 1 : 1.75),
                RatioProps r => r.FontSize * lineHeight + r.TextSpacing + r.Thickness,
                _ => h,
            };
        }

        return (element.Frame.Width, h);
    }

    private static Element? MigrateElement(V2.ElementConfig source, V2.AppConfig v2, Theme theme, (double Width, double Height) canvas)
    {
        var type = source.Kind switch
        {
            V2.ElementType.Cover => ElementType.Cover,
            V2.ElementType.TitleArtist => ElementType.TitleArtist,
            V2.ElementType.Progress => ElementType.Progress,
            V2.ElementType.VerticalLyrics => ElementType.Lyrics,
            V2.ElementType.KaraokeLine => ElementType.Karaoke,
            V2.ElementType.Volume => ElementType.Volume,
            V2.ElementType.Spectrum => ElementType.Spectrum,
            _ => ElementType.Unknown,
        };
        if (type == ElementType.Unknown)
        {
            return null;
        }

        var element = new Element
        {
            Id = source.Id,
            Type = type,
            Name = source.Name ?? "",
            Visible = source.Visible,
            Opacity = source.Opacity,
            Dynamics = new ElementDynamics
            {
                Mode = source.DynamicsMode switch
                {
                    V2.DynamicsMode.Off => DynamicsMode.Off,
                    V2.DynamicsMode.Custom => DynamicsMode.Custom,
                    _ => DynamicsMode.FollowGlobal,
                },
                Intensity = source.DynamicsIntensity,
            },
            Props = ElementCatalog.CreateProps(type),
            Frame = new Frame(),
        };

        var left = source.X;
        switch (source)
        {
            case V2.CoverConfig cover:
                var side = cover.Width > 0 ? cover.Width : V2.CoverConfig.DefaultCoverSize;
                element.Frame.Width = side;
                element.Frame.Height = side;
                break;
            case V2.TitleArtistConfig title:
                element.Frame.Width = title.Width > 0 ? title.Width : V2.TitleArtistConfig.DefaultTitleWidth;
                var tp = (TitleArtistProps)element.Props;
                CopyText(title, tp, theme);
                tp.Align = MapAlign(title.Alignment);
                tp.Order = title.Layout == V2.TitleArtistLayout.ArtistFirst ? TitleOrder.ArtistFirst : TitleOrder.TitleFirst;
                break;
            case V2.VerticalLyricsConfig lyrics:
                element.Frame.Width = lyrics.MaxWidth;
                element.Frame.Height = lyrics.Height > 0 ? lyrics.Height : V2.VerticalLyricsConfig.DefaultViewportHeight;
                var lp = (LyricsProps)element.Props;
                CopyText(lyrics, lp, theme);
                lp.Align = MapAlign(lyrics.Alignment);
                lp.Secondary = Secondary(lyrics, v2);
                lp.LineSpacing = lyrics.LineSpacing;
                lp.CurrentLineScale = lyrics.CurrentLineScale;
                break;
            case V2.KaraokeLineConfig karaoke:
                element.Frame.Width = karaoke.MaxWidth;
                var kp = (KaraokeProps)element.Props;
                CopyText(karaoke, kp, theme);
                kp.Align = MapAlign(karaoke.Alignment);
                kp.Secondary = Secondary(karaoke, v2);
                kp.FillColor = Tokenize(karaoke.KaraokeColor, theme, Theme.TokenNames.KaraokeFill);
                kp.RemainingColor = Tokenize(karaoke.KaraokeRemainingColor, theme, Theme.TokenNames.KaraokeRemaining);
                kp.Sweep = karaoke.KaraokeSweepDirection switch
                {
                    V2.KaraokeSweepDirection.LeftToRight => SweepDirection.LeftToRight,
                    V2.KaraokeSweepDirection.RightToLeft => SweepDirection.RightToLeft,
                    V2.KaraokeSweepDirection.CenterOut => SweepDirection.CenterOut,
                    _ => SweepDirection.Auto,
                };
                kp.Transition = karaoke.KaraokeTransition switch
                {
                    V2.KaraokeTransition.None => LineTransition.None,
                    V2.KaraokeTransition.SlideUp => LineTransition.SlideUp,
                    V2.KaraokeTransition.SlideLeft => LineTransition.SlideLeft,
                    _ => LineTransition.Fade,
                };

                // v2 placed the alignment point (left/center/right of the text) at X.
                left = source.X - AlignFraction(karaoke.Alignment) * karaoke.MaxWidth;
                break;
            case V2.ProgressConfig progress:
                MigrateRatio(progress, (RatioProps)element.Props, element.Frame, theme);
                ((RatioProps)element.Props).Parts = ProgressParts(progress);
                break;
            case V2.VolumeConfig volume:
                MigrateRatio(volume, (RatioProps)element.Props, element.Frame, theme);
                ((RatioProps)element.Props).Parts = VolumeParts(volume);
                break;
            case V2.SpectrumConfig spectrum:
                element.Frame.Width = spectrum.Width;
                element.Frame.Height = spectrum.Height;
                var sp = (SpectrumProps)element.Props;
                sp.BarCount = spectrum.BarCount;
                sp.Gap = spectrum.Gap;
                sp.BarRadius = spectrum.BarRadius;
                sp.MinBarHeight = spectrum.MinBarHeight;
                sp.Growth = spectrum.Growth switch
                {
                    V2.SpectrumGrowth.Down => SpectrumGrowth.Down,
                    V2.SpectrumGrowth.Left => SpectrumGrowth.Left,
                    V2.SpectrumGrowth.Right => SpectrumGrowth.Right,
                    _ => SpectrumGrowth.Up,
                };
                sp.Mirror = spectrum.Mirror;
                sp.Color = Tokenize(spectrum.BaseColor, theme, Theme.TokenNames.Text);
                sp.UseGradient = spectrum.UseGradient;
                sp.GradientColor = Tokenize(spectrum.GradientColor, theme, Theme.TokenNames.Accent);
                sp.Smoothing = spectrum.Smoothing;
                sp.Sensitivity = spectrum.Sensitivity;
                sp.Fps = spectrum.Fps;
                break;
        }

        ConfigNormalizer.NormalizeElement(element);
        var (w, h) = EstimateSize(element);
        element.Frame.Anchor = FrameMath.NearestAnchor(left, source.Y, w, h, canvas.Width, canvas.Height);
        FrameMath.SetTopLeft(element.Frame, left, source.Y, w, h, canvas.Width, canvas.Height);
        return element;
    }

    private static void MigrateRatio(V2.RatioDisplayConfig source, RatioProps props, Frame frame, Theme theme)
    {
        CopyText(source, props, theme);
        props.TextSpacing = source.TextSpacing;
        props.BarColor = props.Color; // v2 drew the bar/ring in the text color
        switch (source.Style)
        {
            case V2.RatioDisplayStyle.Ring:
                props.Style = RatioStyle.Ring;
                props.Thickness = source.RingThickness;
                frame.Width = source.RingDiameter;
                frame.Height = source.RingDiameter;
                break;
            case V2.RatioDisplayStyle.None:
                props.Style = RatioStyle.None;
                frame.Width = source.BarWidth;
                break;
            default:
                props.Style = RatioStyle.Bar;
                frame.Width = source.BarWidth;
                break;
        }
    }

    private static List<Part> ProgressParts(V2.ProgressConfig p)
    {
        var parts = new List<Part>();
        if (p.ShowElapsedTime) parts.Add(new(PartKind.Elapsed, Placement(p.ElapsedTimeAnchor)));
        if (p.ShowRemainingTime) parts.Add(new(PartKind.Remaining, Placement(p.RemainingTimeAnchor)));
        if (p.ShowTotalTime) parts.Add(new(PartKind.Total, Placement(p.TotalTimeAnchor)));
        if (p.ShowPercent) parts.Add(new(PartKind.Percent, Placement(p.PercentAnchor)));
        return parts;
    }

    private static List<Part> VolumeParts(V2.VolumeConfig v)
    {
        var parts = new List<Part>();
        if (v.ShowIcon) parts.Add(new(PartKind.VolumeIcon, Placement(v.IconAnchor)));
        if (v.ShowPercent) parts.Add(new(PartKind.VolumePercent, Placement(v.PercentAnchor)));
        return parts;
    }

    private static PartPlacement Placement(V2.PieceAnchor anchor) => anchor switch
    {
        V2.PieceAnchor.Bottom => PartPlacement.Bottom,
        V2.PieceAnchor.Left => PartPlacement.Left,
        V2.PieceAnchor.Right => PartPlacement.Right,
        V2.PieceAnchor.Center => PartPlacement.Center,
        _ => PartPlacement.Top,
    };

    private static void CopyText(V2.TextElementConfig source, TextProps props, Theme theme)
    {
        props.Font = Tokenize(source.FontFamily, theme, Theme.TokenNames.Font);
        props.ChineseFont = string.IsNullOrWhiteSpace(source.ChineseFontFamily)
            ? ""
            : Tokenize(source.ChineseFontFamily, theme, Theme.TokenNames.ChineseFont);
        props.FontSize = source.FontSize;
        props.Color = Tokenize(source.FontColor, theme, Theme.TokenNames.Text);
        props.Weight = Enum.TryParse<TextWeight>(source.FontWeight, ignoreCase: true, out var weight) ? weight : TextWeight.Normal;
        props.Italic = string.Equals(source.FontStyle, "Italic", StringComparison.OrdinalIgnoreCase);
    }

    private static SecondaryLineMode Secondary(V2.LyricsElementConfig lyrics, V2.AppConfig v2)
        => lyrics.ShowTranslation && v2.ShowTranslation ? SecondaryLineMode.Translation : SecondaryLineMode.None;

    private static TextAlign MapAlign(V2.ElementAlignment alignment) => alignment switch
    {
        V2.ElementAlignment.Left => TextAlign.Left,
        V2.ElementAlignment.Right => TextAlign.Right,
        _ => TextAlign.Center,
    };

    private static double AlignFraction(V2.ElementAlignment alignment) => alignment switch
    {
        V2.ElementAlignment.Left => 0,
        V2.ElementAlignment.Right => 1,
        _ => 0.5,
    };

    /// <summary>Returns <c>@token</c> when <paramref name="value"/> equals the theme's value for it, else the literal.</summary>
    private static string Tokenize(string? value, Theme theme, string token)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "@" + token;
        }

        return theme.Tokens.TryGetValue(token, out var themed) && string.Equals(themed, value, StringComparison.OrdinalIgnoreCase)
            ? "@" + token
            : value;
    }

    private static Theme BuildTheme(IEnumerable<V2.ElementConfig> elements)
    {
        var list = elements.ToList();
        var text = list.OfType<V2.TextElementConfig>().ToList();
        var karaoke = list.OfType<V2.KaraokeLineConfig>().ToList();
        var spectrum = list.OfType<V2.SpectrumConfig>().ToList();

        var theme = new Theme { Id = MigratedThemeId, Name = MigratedThemeName };
        void Put(string token, IEnumerable<string?> values)
        {
            var common = MostCommon(values);
            if (common is not null)
            {
                theme.Tokens[token] = common;
            }
        }

        Put(Theme.TokenNames.Text, text.Select(t => t.FontColor));
        Put(Theme.TokenNames.Font, text.Select(t => t.FontFamily));
        Put(Theme.TokenNames.ChineseFont, text.Select(t => t.ChineseFontFamily));
        Put(Theme.TokenNames.KaraokeFill, karaoke.Select(k => k.KaraokeColor));
        Put(Theme.TokenNames.KaraokeRemaining, karaoke.Select(k => k.KaraokeRemainingColor));
        Put(Theme.TokenNames.Accent, spectrum.Where(s => s.UseGradient).Select(s => s.GradientColor));
        return theme;
    }

    private static string? MostCommon(IEnumerable<string?> values)
        => values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .GroupBy(v => v!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();
}
