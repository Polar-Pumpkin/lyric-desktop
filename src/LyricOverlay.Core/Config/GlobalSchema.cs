namespace LyricOverlay.Core.Config;

/// <summary>
/// Canvas-wide parameters that are not tied to one element: player connection, lyrics timing, global dynamics and
/// general display options. Specs are rooted at <see cref="AppConfig"/>, so the inspector renders them with the same
/// machinery as element parameters. Hotkeys, visibility rules and themes have their own editors.
/// </summary>
public static class GlobalSchema
{
    public static IReadOnlyList<ParamSpec> All { get; } =
    [
        G("Connection.Mode", "连接方式", "连接", editor: ParamEditor.Choice),
        G("Connection.McpPort", "MCP 端口", "连接", min: 1, max: 65535, step: 1),
        G("Connection.McpToken", "MCP 令牌", "连接", editor: ParamEditor.Text),
        G("Lyrics.OffsetMs", "歌词偏移", "歌词", min: -60000, max: 60000, step: 50, unit: "ms"),
        G("Dynamics.Enabled", "全局律动", "律动", editor: ParamEditor.Toggle),
        G("Dynamics.Intensity", "律动强度", "律动", editor: ParamEditor.Slider,
            min: DynamicsConfig.MinIntensity, max: DynamicsConfig.MaxIntensity, step: 0.05),
        G("Dynamics.BreathWeight", "呼吸占比", "律动", ParamTier.Advanced, ParamEditor.Slider, min: 0, max: 1, step: 0.05),
        G("Dynamics.PulseWeight", "脉冲占比", "律动", ParamTier.Advanced, ParamEditor.Slider, min: 0, max: 1, step: 0.05),
        G("Interaction.Mode", "点击模式", "交互", editor: ParamEditor.Choice),
        G("Interaction.Modifier", "修饰键", "交互", editor: ParamEditor.Choice),
        G("General.AutoStart", "开机自启", "通用", editor: ParamEditor.Toggle),
        G("General.ShowShadow", "文字阴影", "通用", editor: ParamEditor.Toggle),
        G("General.ShowOutline", "文字描边", "通用", editor: ParamEditor.Toggle),
        G("General.OutlineColor", "描边颜色", "通用", ParamTier.Advanced, ParamEditor.Color),
        G("General.OutlineThickness", "描边粗细", "通用", ParamTier.Advanced, min: 0, max: 20, step: 1, unit: "px"),
        G("SystemStatus.HwinfoEnabled", "HWiNFO 数据源", "系统状态", editor: ParamEditor.Toggle),
    ];

    private static ParamSpec G(
        string path,
        string label,
        string group,
        ParamTier tier = ParamTier.Basic,
        ParamEditor editor = ParamEditor.Number,
        double? min = null,
        double? max = null,
        double? step = null,
        string unit = "")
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
            RootType = typeof(AppConfig),
        };
}
