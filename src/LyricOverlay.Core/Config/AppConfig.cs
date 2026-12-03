namespace LyricOverlay.Core.Config;

/// <summary>Root of the v3 configuration file.</summary>
public sealed class AppConfig
{
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;
    public string ActiveLayoutId { get; set; } = "";
    public List<LayoutScheme> Layouts { get; set; } = new();

    /// <summary>User themes; built-in themes are not stored here.</summary>
    public List<Theme> Themes { get; set; } = new();

    public HotkeyConfig Hotkeys { get; set; } = new();
    public VisibilityRules Visibility { get; set; } = new();

    /// <summary>点击模式 for interactive elements (ADR 0006).</summary>
    public InteractionRules Interaction { get; set; } = new();

    public ConnectionConfig Connection { get; set; } = new();
    public LyricsConfig Lyrics { get; set; } = new();
    public DynamicsConfig Dynamics { get; set; } = new();
    public GeneralConfig General { get; set; } = new();
    public SystemStatusConfig SystemStatus { get; set; } = new();

    public LayoutScheme? ActiveLayout
        => Layouts.FirstOrDefault(l => l.Id == ActiveLayoutId) ?? Layouts.FirstOrDefault();
}

/// <summary>布局方案: a named set of elements, the theme it uses, and which display it targets.</summary>
public sealed class LayoutScheme
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string ThemeId { get; set; } = Theme.DefaultId;
    public DisplayPolicy Display { get; set; } = new();

    /// <summary>
    /// Work-area height (DIPs) the layout was designed at. Element sizes are in these units and
    /// scale by <c>workAreaHeight / DesignHeight</c>, so a layout keeps its proportions on any monitor.
    /// </summary>
    public double DesignHeight { get; set; } = DefaultDesignHeight;

    public const double DefaultDesignHeight = 1040;

    public List<Element> Elements { get; set; } = new();
}

public sealed class DisplayPolicy
{
    public DisplayMode Mode { get; set; } = DisplayMode.Primary;

    /// <summary>Device name (e.g. <c>\\.\DISPLAY2</c>) when <see cref="Mode"/> is ByDeviceName.</summary>
    public string DeviceName { get; set; } = "";
}

/// <summary>A global hotkey as a gesture string such as <c>Ctrl+Alt+L</c>; empty disables it.</summary>
public sealed class HotkeyConfig
{
    public string ToggleOverlay { get; set; } = "Ctrl+Alt+L";
    public string ToggleEditor { get; set; } = "Ctrl+Alt+E";
    public string NextLayout { get; set; } = "Ctrl+Alt+N";
    public string ToggleClickThroughHover { get; set; } = "Ctrl+Alt+H";
}

/// <summary>显隐规则: when the overlay hides, dims or switches layout automatically.</summary>
public sealed class VisibilityRules
{
    public bool HoverDim { get; set; } = true;

    /// <summary>Opacity while the cursor is over an element (0..1).</summary>
    public double HoverOpacity { get; set; } = 0.2;

    public FullscreenAction Fullscreen { get; set; } = FullscreenAction.Hide;
    public string FullscreenLayoutId { get; set; } = "";

    public bool FadeWhenPaused { get; set; }

    /// <summary>Seconds after pausing before the overlay fades out.</summary>
    public double PausedFadeDelaySeconds { get; set; } = 5;

    public List<ProcessRule> Processes { get; set; } = new();
}

public sealed class ProcessRule
{
    /// <summary>Executable name without path, e.g. <c>obs64.exe</c>; compared case-insensitively.</summary>
    public string ProcessName { get; set; } = "";

    public ProcessAction Action { get; set; } = ProcessAction.Hide;
    public string LayoutId { get; set; } = "";
}

public sealed class ConnectionConfig
{
    public ConnectionMode Mode { get; set; } = ConnectionMode.Auto;
    public int McpPort { get; set; } = 18888;
    public string McpToken { get; set; } = "";
}

public sealed class LyricsConfig
{
    /// <summary>Global lyric offset in milliseconds; positive shows lines later.</summary>
    public int OffsetMs { get; set; }
}

public sealed class DynamicsConfig
{
    public const double MinIntensity = 0.0;
    public const double MaxIntensity = 2.0;

    public bool Enabled { get; set; } = true;
    public double Intensity { get; set; } = 1.0;
    public double BreathWeight { get; set; } = 0.6;
    public double PulseWeight { get; set; } = 1.0;
}

public sealed class GeneralConfig
{
    public bool AutoStart { get; set; }

    /// <summary>Show advanced parameters in the inspector (参数层级).</summary>
    public bool ShowAdvanced { get; set; }

    public bool ShowShadow { get; set; } = true;
    public bool ShowOutline { get; set; } = true;
    public string OutlineColor { get; set; } = "#FF000000";
    public double OutlineThickness { get; set; } = 2;
}

/// <summary>系统状态 global settings (ADR 0007).</summary>
public sealed class SystemStatusConfig
{
    /// <summary>HWiNFO 数据源; off means the shared memory is never opened.</summary>
    public bool HwinfoEnabled { get; set; }
}
