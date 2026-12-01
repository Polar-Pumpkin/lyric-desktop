using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Theming;

/// <summary>
/// A named set of parameter values for one element type. Keys are <see cref="ParamSpec.Path"/>s;
/// applying a preset changes exactly those parameters and nothing else (position, size, name…).
/// </summary>
public sealed record StylePreset(string Id, string Name, ElementType Type, IReadOnlyDictionary<string, object?> Values)
{
    /// <summary>Applies the preset in place. Returns the paths that were set.</summary>
    public IReadOnlyList<string> Apply(Element element)
    {
        if (element.Type != Type)
        {
            return Array.Empty<string>();
        }

        var specs = ParamSchema.For(Type);
        var applied = new List<string>();
        foreach (var (path, value) in Values)
        {
            var spec = specs.FirstOrDefault(s => s.Path == path);
            if (spec is null)
            {
                continue;
            }

            spec.SetValue(element, value is List<Part> parts ? parts.Select(p => new Part(p.Kind, p.Placement)).ToList() : value);
            applied.Add(path);
        }

        return applied;
    }
}

/// <summary>Built-in style presets, 2–3 per element type.</summary>
public static class StylePresets
{
    public static readonly IReadOnlyList<StylePreset> All = new StylePreset[]
    {
        P("cover-rounded", "圆角", ElementType.Cover, ("Props.CornerRadius", 16.0)),
        P("cover-square", "直角", ElementType.Cover, ("Props.CornerRadius", 0.0)),
        P("cover-circle", "圆形", ElementType.Cover, ("Props.CornerRadius", 200.0)),

        P("title-classic", "经典", ElementType.TitleArtist,
            ("Props.FontSize", 28.0), ("Props.Weight", TextWeight.SemiBold), ("Props.ArtistScale", 0.7), ("Props.Order", TitleOrder.TitleFirst)),
        P("title-compact", "紧凑", ElementType.TitleArtist,
            ("Props.FontSize", 20.0), ("Props.Weight", TextWeight.Normal), ("Props.ArtistScale", 0.85)),

        P("lyrics-focus", "聚焦", ElementType.Lyrics,
            ("Props.CurrentLineScale", 1.3), ("Props.InactiveOpacity", 0.35), ("Props.LineSpacing", 14.0)),
        P("lyrics-even", "平铺", ElementType.Lyrics,
            ("Props.CurrentLineScale", 1.0), ("Props.InactiveOpacity", 0.7), ("Props.LineSpacing", 10.0)),

        P("karaoke-sweep", "扫色", ElementType.Karaoke,
            ("Props.Sweep", SweepDirection.Auto), ("Props.Transition", LineTransition.Fade), ("Props.Weight", TextWeight.SemiBold)),
        P("karaoke-stage", "舞台", ElementType.Karaoke,
            ("Props.FontSize", 44.0), ("Props.Weight", TextWeight.Bold), ("Props.Transition", LineTransition.SlideUp)),
        P("karaoke-plain", "朴素", ElementType.Karaoke,
            ("Props.FontSize", 28.0), ("Props.Weight", TextWeight.Normal), ("Props.Transition", LineTransition.None)),

        P("progress-bar", "进度条", ElementType.Progress,
            ("Props.Style", RatioStyle.Bar), ("Props.Thickness", 6.0),
            ("Props.Parts", new List<Part> { new(PartKind.Elapsed, PartPlacement.Top), new(PartKind.Total, PartPlacement.Top) })),
        P("progress-ring", "圆环", ElementType.Progress,
            ("Props.Style", RatioStyle.Ring), ("Props.Thickness", 8.0),
            ("Props.Parts", new List<Part> { new(PartKind.Percent, PartPlacement.Center) })),
        P("progress-text", "纯文字", ElementType.Progress,
            ("Props.Style", RatioStyle.None),
            ("Props.Parts", new List<Part> { new(PartKind.Elapsed, PartPlacement.Left), new(PartKind.Remaining, PartPlacement.Right) })),

        P("volume-bar", "音量条", ElementType.Volume,
            ("Props.Style", RatioStyle.Bar), ("Props.Thickness", 6.0),
            ("Props.Parts", new List<Part> { new(PartKind.VolumeIcon, PartPlacement.Left), new(PartKind.VolumePercent, PartPlacement.Right) })),
        P("volume-ring", "圆环", ElementType.Volume,
            ("Props.Style", RatioStyle.Ring), ("Props.Thickness", 8.0),
            ("Props.Parts", new List<Part> { new(PartKind.VolumeIcon, PartPlacement.Center) })),

        P("spectrum-bars", "柱状", ElementType.Spectrum,
            ("Props.BarCount", 64.0), ("Props.Gap", 3.0), ("Props.BarRadius", 2.0), ("Props.Mirror", false), ("Props.Growth", SpectrumGrowth.Up)),
        P("spectrum-mirror", "镜像", ElementType.Spectrum,
            ("Props.BarCount", 96.0), ("Props.Gap", 2.0), ("Props.BarRadius", 1.0), ("Props.Mirror", true)),
        P("spectrum-fine", "细密", ElementType.Spectrum,
            ("Props.BarCount", 192.0), ("Props.Gap", 1.0), ("Props.BarRadius", 0.0), ("Props.Mirror", false)),
    };

    public static IReadOnlyList<StylePreset> For(ElementType type) => All.Where(p => p.Type == type).ToList();

    private static StylePreset P(string id, string name, ElementType type, params (string Path, object? Value)[] values)
        => new(id, name, type, values.ToDictionary(v => v.Path, v => v.Value));
}
