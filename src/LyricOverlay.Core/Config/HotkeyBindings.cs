namespace LyricOverlay.Core.Config;

public enum HotkeyAction
{
    ToggleOverlay,
    ToggleEditor,
    NextLayout,
    ToggleClickThroughHover,
}

/// <summary>Why a configured hotkey cannot be used.</summary>
public enum HotkeyProblem
{
    None,

    /// <summary>The text is not a valid gesture (unknown key, or no Ctrl/Alt/Win modifier).</summary>
    Invalid,

    /// <summary>Another action in the same config uses the same gesture.</summary>
    Duplicate,

    /// <summary>Windows refused the registration, usually because another program already owns the gesture.</summary>
    InUse,
}

/// <summary>Maps <see cref="HotkeyAction"/> to the <see cref="HotkeyConfig"/> properties and finds config-level conflicts.</summary>
public static class HotkeyBindings
{
    public static IReadOnlyList<HotkeyAction> All { get; } = Enum.GetValues<HotkeyAction>();

    public static string Describe(HotkeyProblem problem) => problem switch
    {
        HotkeyProblem.Invalid => "无效的热键（需包含 Ctrl、Alt 或 Win）",
        HotkeyProblem.Duplicate => "与其他热键重复",
        HotkeyProblem.InUse => "已被其他程序占用",
        _ => "",
    };

    public static string Label(HotkeyAction action) => action switch
    {
        HotkeyAction.ToggleOverlay => "显示/隐藏歌词",
        HotkeyAction.ToggleEditor => "编辑模式",
        HotkeyAction.NextLayout => "下一个布局方案",
        HotkeyAction.ToggleClickThroughHover => "临时穿透变淡",
        _ => action.ToString(),
    };

    public static string Get(HotkeyConfig config, HotkeyAction action) => action switch
    {
        HotkeyAction.ToggleOverlay => config.ToggleOverlay,
        HotkeyAction.ToggleEditor => config.ToggleEditor,
        HotkeyAction.NextLayout => config.NextLayout,
        HotkeyAction.ToggleClickThroughHover => config.ToggleClickThroughHover,
        _ => "",
    };

    public static void Set(HotkeyConfig config, HotkeyAction action, string? gesture)
    {
        var value = HotkeyGesture.Canonical(gesture);
        switch (action)
        {
            case HotkeyAction.ToggleOverlay:
                config.ToggleOverlay = value;
                break;
            case HotkeyAction.ToggleEditor:
                config.ToggleEditor = value;
                break;
            case HotkeyAction.NextLayout:
                config.NextLayout = value;
                break;
            case HotkeyAction.ToggleClickThroughHover:
                config.ToggleClickThroughHover = value;
                break;
        }
    }

    /// <summary>
    /// The problem with each non-empty hotkey in <paramref name="config"/>. Empty hotkeys (disabled) are omitted;
    /// every action sharing a gesture is reported as <see cref="HotkeyProblem.Duplicate"/>.
    /// </summary>
    public static IReadOnlyDictionary<HotkeyAction, HotkeyProblem> FindProblems(HotkeyConfig config)
    {
        var problems = new Dictionary<HotkeyAction, HotkeyProblem>();
        var parsed = new Dictionary<HotkeyAction, HotkeyGesture>();
        foreach (var action in All)
        {
            var text = Get(config, action);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (HotkeyGesture.TryParse(text, out var gesture) && gesture.IsValid)
            {
                parsed[action] = gesture;
            }
            else
            {
                problems[action] = HotkeyProblem.Invalid;
            }
        }

        foreach (var group in parsed.GroupBy(p => p.Value).Where(g => g.Count() > 1))
        {
            foreach (var (action, _) in group)
            {
                problems[action] = HotkeyProblem.Duplicate;
            }
        }

        return problems;
    }
}
