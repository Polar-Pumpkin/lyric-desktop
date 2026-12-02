namespace LyricOverlay.Core.Config;

/// <summary>
/// Parameter lists per element type. Order is the inspector display order. Each type keeps 4–6 visible
/// <see cref="ParamTier.Basic"/> parameters; everything else is <see cref="ParamTier.Advanced"/>.
/// </summary>
public static class ParamSchema
{
    private static readonly Dictionary<ElementType, IReadOnlyList<ParamSpec>> ByType = Build();

    public static IReadOnlyList<ParamSpec> For(ElementType type)
        => ByType.TryGetValue(type, out var specs) ? specs : Common<UnknownProps>();

    private static Dictionary<ElementType, IReadOnlyList<ParamSpec>> Build() => new()
    {
        [ElementType.Cover] =
        [
            .. Common<CoverProps>(),
            P<CoverProps>("Props.CornerRadius", "圆角", "外观", min: 0, max: 200, step: 1, unit: "px"),
        ],
        [ElementType.TitleArtist] =
        [
            .. Common<TitleArtistProps>(),
            .. Text<TitleArtistProps>(),
            P<TitleArtistProps>("Props.Order", "顺序", "文字", ParamTier.Advanced, editor: ParamEditor.Choice),
            P<TitleArtistProps>("Props.ArtistColor", "作者颜色", "文字", editor: ParamEditor.Color),
            P<TitleArtistProps>("Props.ArtistScale", "作者字号比例", "文字", ParamTier.Advanced, min: 0.3, max: 1.5, step: 0.05),
        ],
        [ElementType.Lyrics] =
        [
            .. Common<LyricsProps>(),
            .. Text<LyricsProps>(),
            P<LyricsProps>("Props.Secondary", "副行", "歌词", ParamTier.Advanced, editor: ParamEditor.Choice),
            P<LyricsProps>("Props.SecondaryColor", "副行颜色", "歌词", ParamTier.Advanced, editor: ParamEditor.Color),
            P<LyricsProps>("Props.HighlightColor", "当前行颜色", "歌词", editor: ParamEditor.Color),
            P<LyricsProps>("Props.LineSpacing", "行距", "歌词", ParamTier.Advanced, min: 0, max: 100, step: 1, unit: "px"),
            P<LyricsProps>("Props.CurrentLineScale", "当前行放大", "歌词", ParamTier.Advanced, min: 1, max: 2, step: 0.05),
            P<LyricsProps>("Props.InactiveOpacity", "非当前行不透明度", "歌词", ParamTier.Advanced, editor: ParamEditor.Slider, min: 0, max: 1, step: 0.05),
        ],
        [ElementType.Karaoke] =
        [
            .. Common<KaraokeProps>(),
            .. Text<KaraokeProps>(),
            P<KaraokeProps>("Props.FillColor", "已唱颜色", "卡拉 OK", editor: ParamEditor.Color),
            P<KaraokeProps>("Props.RemainingColor", "未唱颜色", "卡拉 OK", editor: ParamEditor.Color),
            P<KaraokeProps>("Props.Secondary", "副行", "卡拉 OK", ParamTier.Advanced, editor: ParamEditor.Choice),
            P<KaraokeProps>("Props.SecondaryColor", "副行颜色", "卡拉 OK", ParamTier.Advanced, editor: ParamEditor.Color),
            P<KaraokeProps>("Props.Sweep", "填充方向", "卡拉 OK", ParamTier.Advanced, editor: ParamEditor.Choice),
            P<KaraokeProps>("Props.Transition", "换行动画", "卡拉 OK", ParamTier.Advanced, editor: ParamEditor.Choice),
        ],
        [ElementType.Progress] = [.. Common<ProgressProps>(), .. Ratio<ProgressProps>()],
        [ElementType.Volume] = [.. Common<VolumeProps>(), .. Ratio<VolumeProps>()],
        [ElementType.Spectrum] =
        [
            .. Common<SpectrumProps>(),
            P<SpectrumProps>("Props.BarCount", "条数", "频谱", min: SpectrumProps.MinBarCount, max: SpectrumProps.MaxBarCount, step: 1),
            P<SpectrumProps>("Props.Color", "颜色", "频谱", editor: ParamEditor.Color),
            P<SpectrumProps>("Props.UseGradient", "渐变", "频谱", ParamTier.Advanced, editor: ParamEditor.Toggle),
            P<SpectrumProps>("Props.GradientColor", "渐变颜色", "频谱", ParamTier.Advanced, editor: ParamEditor.Color,
                visibleWhen: e => e.Props is SpectrumProps { UseGradient: true }),
            P<SpectrumProps>("Props.Growth", "生长方向", "频谱", editor: ParamEditor.Choice),
            P<SpectrumProps>("Props.Mirror", "镜像", "频谱", ParamTier.Advanced, editor: ParamEditor.Toggle),
            P<SpectrumProps>("Props.Gap", "间距", "频谱", ParamTier.Advanced, min: 0, max: 40, step: 1, unit: "px"),
            P<SpectrumProps>("Props.BarRadius", "圆角", "频谱", ParamTier.Advanced, min: 0, max: 40, step: 1, unit: "px"),
            P<SpectrumProps>("Props.MinBarHeight", "最小高度", "频谱", ParamTier.Advanced, min: 0, max: 40, step: 1, unit: "px"),
            P<SpectrumProps>("Props.Sensitivity", "灵敏度", "频谱", ParamTier.Advanced, editor: ParamEditor.Slider, min: 0.25, max: 4, step: 0.05),
            P<SpectrumProps>("Props.Smoothing", "平滑", "频谱", ParamTier.Advanced, editor: ParamEditor.Slider, min: 0, max: 1, step: 0.05),
            P<SpectrumProps>("Props.Fps", "帧率", "频谱", ParamTier.Advanced, editor: ParamEditor.Choice, allowed: [24, 30, 60]),
        ],
    };

    private static ParamSpec[] Common<T>() where T : ElementProps =>
    [
        P<T>("Name", "名称", "常规", ParamTier.Advanced, editor: ParamEditor.Text),
        P<T>("Visible", "显示", "常规", ParamTier.Advanced, editor: ParamEditor.Toggle),
        P<T>("Opacity", "不透明度", "常规", editor: ParamEditor.Slider, min: 0, max: 1, step: 0.05),
        P<T>("Frame.Anchor", "锚点", "位置", ParamTier.Advanced, editor: ParamEditor.Choice),
        P<T>("Frame.OffsetX", "水平偏移", "位置", ParamTier.Advanced, min: -1, max: 1, step: 0.005),
        P<T>("Frame.OffsetY", "垂直偏移", "位置", ParamTier.Advanced, min: -1, max: 1, step: 0.005),
        P<T>("Frame.Width", "宽度", "位置", min: 0, max: 8000, step: 1, unit: "px"),
        P<T>("Frame.Height", "高度", "位置", min: 0, max: 8000, step: 1, unit: "px",
            visibleWhen: e => !ElementCatalog.AutoHeight(e.Type)),
        P<T>("Dynamics.Mode", "律动", "律动", ParamTier.Advanced, editor: ParamEditor.Choice),
        P<T>("Dynamics.Intensity", "律动强度", "律动", ParamTier.Advanced, editor: ParamEditor.Slider,
            min: DynamicsConfig.MinIntensity, max: DynamicsConfig.MaxIntensity, step: 0.05,
            visibleWhen: e => e.Dynamics.Mode == DynamicsMode.Custom),
    ];

    private static ParamSpec[] Text<T>() where T : TextProps =>
    [
        P<T>("Props.FontSize", "字号", "文字", min: 6, max: 400, step: 1, unit: "px"),
        P<T>("Props.Color", "颜色", "文字", editor: ParamEditor.Color),
        P<T>("Props.Align", "对齐", "文字", ParamTier.Advanced, editor: ParamEditor.Choice),
        P<T>("Props.Font", "字体", "文字", ParamTier.Advanced, editor: ParamEditor.Font),
        P<T>("Props.ChineseFont", "中文字体", "文字", ParamTier.Advanced, editor: ParamEditor.Font),
        P<T>("Props.Weight", "字重", "文字", ParamTier.Advanced, editor: ParamEditor.Choice),
        P<T>("Props.Italic", "斜体", "文字", ParamTier.Advanced, editor: ParamEditor.Toggle),
    ];

    private static ParamSpec[] Ratio<T>() where T : RatioProps =>
    [
        P<T>("Props.Style", "样式", "外观", editor: ParamEditor.Choice),
        P<T>("Props.BarColor", "条颜色", "外观", editor: ParamEditor.Color),
        P<T>("Props.Thickness", "粗细", "外观", min: 1, max: 60, step: 1, unit: "px"),
        P<T>("Props.Parts", "文字部件", "文字", editor: ParamEditor.Parts),
        P<T>("Props.FontSize", "字号", "文字", ParamTier.Advanced, min: 6, max: 400, step: 1, unit: "px"),
        P<T>("Props.Color", "文字颜色", "文字", ParamTier.Advanced, editor: ParamEditor.Color),
        P<T>("Props.TextSpacing", "文字间距", "文字", ParamTier.Advanced, min: 0, max: 100, step: 1, unit: "px"),
        P<T>("Props.Font", "字体", "文字", ParamTier.Advanced, editor: ParamEditor.Font),
        P<T>("Props.Weight", "字重", "文字", ParamTier.Advanced, editor: ParamEditor.Choice),
    ];

    private static ParamSpec P<T>(
        string path,
        string label,
        string group,
        ParamTier tier = ParamTier.Basic,
        ParamEditor editor = ParamEditor.Number,
        double? min = null,
        double? max = null,
        double? step = null,
        string unit = "",
        IReadOnlyList<double>? allowed = null,
        Func<Element, bool>? visibleWhen = null) where T : ElementProps
        => new()
        {
            Path = path,
            Label = label,
            Group = group,
            Tier = tier,
            Editor = editor,
            Min = min,
            Max = max,
            Step = step,
            Unit = unit,
            Allowed = allowed,
            VisibleWhen = visibleWhen,
            PropsType = typeof(T),
        };
}
