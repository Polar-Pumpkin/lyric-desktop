using LyricOverlay.Core.Config;

namespace LyricOverlay.App.Editor;

/// <summary>Chinese labels for the enum values the inspector offers in choice editors.</summary>
internal static class EnumLabels
{
    /// <summary>All values of <paramref name="enumType"/> with their display labels, in declaration order.</summary>
    public static IReadOnlyList<(object Value, string Label)> Options(Type enumType)
        => Enum.GetValues(enumType).Cast<object>().Select(v => (v, Of(v))).ToList();

    public static string Of(object value) => value switch
    {
        Anchor a => a switch
        {
            Anchor.Center => "居中",
            Anchor.TopLeft => "左上",
            Anchor.Top => "上",
            Anchor.TopRight => "右上",
            Anchor.Left => "左",
            Anchor.Right => "右",
            Anchor.BottomLeft => "左下",
            Anchor.Bottom => "下",
            Anchor.BottomRight => "右下",
            _ => a.ToString(),
        },
        TextAlign a => a switch
        {
            TextAlign.Center => "居中",
            TextAlign.Left => "靠左",
            TextAlign.Right => "靠右",
            _ => a.ToString(),
        },
        TextWeight w => w switch
        {
            TextWeight.Normal => "常规",
            TextWeight.Light => "细体",
            TextWeight.SemiBold => "半粗",
            TextWeight.Bold => "粗体",
            _ => w.ToString(),
        },
        SweepDirection s => s switch
        {
            SweepDirection.Auto => "自动",
            SweepDirection.LeftToRight => "从左到右",
            SweepDirection.RightToLeft => "从右到左",
            SweepDirection.CenterOut => "从中间向外",
            _ => s.ToString(),
        },
        LineTransition t => t switch
        {
            LineTransition.Fade => "淡入淡出",
            LineTransition.None => "无",
            LineTransition.SlideUp => "上滑",
            LineTransition.SlideLeft => "左滑",
            _ => t.ToString(),
        },
        SecondaryLineMode m => m switch
        {
            SecondaryLineMode.None => "不显示",
            SecondaryLineMode.Translation => "翻译",
            SecondaryLineMode.Romanization => "罗马音",
            SecondaryLineMode.TranslationAndRomanization => "翻译 + 罗马音",
            _ => m.ToString(),
        },
        RatioStyle s => s switch
        {
            RatioStyle.Bar => "条形",
            RatioStyle.Ring => "圆环",
            RatioStyle.None => "仅文字",
            _ => s.ToString(),
        },
        TitleOrder o => o switch
        {
            TitleOrder.TitleFirst => "标题在前",
            TitleOrder.ArtistFirst => "作者在前",
            _ => o.ToString(),
        },
        SpectrumGrowth g => g switch
        {
            SpectrumGrowth.Up => "向上",
            SpectrumGrowth.Down => "向下",
            SpectrumGrowth.Left => "向左",
            SpectrumGrowth.Right => "向右",
            _ => g.ToString(),
        },
        DynamicsMode d => d switch
        {
            DynamicsMode.FollowGlobal => "跟随全局",
            DynamicsMode.Off => "关闭",
            DynamicsMode.Custom => "自定义",
            _ => d.ToString(),
        },
        PartKind k => k switch
        {
            PartKind.Elapsed => "已播放",
            PartKind.Remaining => "剩余时间",
            PartKind.Total => "总时长",
            PartKind.Percent => "百分比",
            PartKind.VolumeIcon => "音量图标",
            PartKind.VolumePercent => "音量百分比",
            _ => k.ToString(),
        },
        PartPlacement p => p switch
        {
            PartPlacement.Top => "上方",
            PartPlacement.Bottom => "下方",
            PartPlacement.Left => "左侧",
            PartPlacement.Right => "右侧",
            PartPlacement.Center => "中央",
            _ => p.ToString(),
        },
        ConnectionMode c => c switch
        {
            ConnectionMode.Auto => "自动",
            ConnectionMode.LegacyApi => "旧版 API",
            ConnectionMode.Mcp => "MCP",
            _ => c.ToString(),
        },
        _ => value.ToString() ?? "",
    };
}
