using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Configuration;

public sealed class AppConfig
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public List<ElementConfig> Elements { get; set; } = new();

    /// <summary>
    /// Global: device name of the target display (e.g. "\\.\DISPLAY1");
    /// empty means the primary display. The overlay window and element coordinates move to
    /// this display when it changes.
    /// </summary>
    public string TargetDisplayDeviceName { get; set; } = "";

    /// <summary>
    /// Width of the overlay canvas in DIPs that the element positions were last laid out
    /// for. When the target display's size changes, elements migrate proportionally from
    /// this size to the new one; 0 means "unknown" (no migration).
    /// </summary>
    public double CanvasWidth { get; set; }

    /// <summary>See <see cref="CanvasWidth"/>, for the canvas height.</summary>
    public double CanvasHeight { get; set; }

    /// <summary>Global: whether translations render under lyric lines on all lyrics elements.</summary>
    public bool ShowTranslation { get; set; } = true;

    /// <summary>Global: whether all elements render a drop shadow under their content. Default on.</summary>
    public bool ShowElementShadow { get; set; } = true;

    /// <summary>Global: whether all elements render a stroke outline (text glyphs or the cover's border). Default on.</summary>
    public bool ShowElementOutline { get; set; } = true;

    /// <summary>Global: color of the element outline, as an ARGB hex string.</summary>
    public string ElementOutlineColor { get; set; } = "#FF000000";

    /// <summary>Global: thickness of the element outline, in DIPs; 0 means no outline.</summary>
    public double ElementOutlineThickness { get; set; } = 2;

    /// <summary>Global: whether the app starts with Windows (registry Run key). Default off.</summary>
    public bool AutoStart { get; set; }

    /// <summary>
    /// Which YesPlayMusic backend to talk to. <see cref="YesPlayMusic.YesPlayMusicMode.Auto"/>
    /// tries the legacy 0.4.x API and falls back to the 3.0 MCP server.
    /// </summary>
    public YesPlayMusicMode YesPlayMusicMode { get; set; } = LyricOverlay.Core.YesPlayMusic.YesPlayMusicMode.Auto;

    /// <summary>Port of the YesPlayMusic 3.0 MCP server (设置 → MCP), default 18888.</summary>
    public int YesPlayMusicMcpPort { get; set; } = 18888;

    /// <summary>Bearer token for the MCP server; empty unless authentication was enabled.</summary>
    public string YesPlayMusicMcpToken { get; set; } = "";

    /// <summary>Global: audio-reactive dynamics master settings (breath/pulse intensity and weights).</summary>
    public DynamicsConfig Dynamics { get; set; } = new();

    /// <summary>Whether the editor window's saved bounds below are valid; false until the first edit session.</summary>
    public bool EditorWindowBoundsSaved { get; set; }

    /// <summary>Saved editor window bounds in DIPs, restored across sessions so the
    /// resizable editor reopens where the user left it.</summary>
    public double EditorWindowLeft { get; set; }
    public double EditorWindowTop { get; set; }
    public double EditorWindowWidth { get; set; }
    public double EditorWindowHeight { get; set; }

    /// <summary>
    /// Whether the default element set has been seeded into this config. Once true, the
    /// app never seeds again — so a user who deletes every element keeps an empty list
    /// across restarts.
    /// </summary>
    public bool Seeded { get; set; }

    public static AppConfig CreateDefault() => new();
}
