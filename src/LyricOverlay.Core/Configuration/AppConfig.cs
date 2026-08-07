namespace LyricOverlay.Core.Configuration;

public sealed class AppConfig
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public List<ElementConfig> Elements { get; set; } = new();

    /// <summary>
    /// Global: device name of the target display (WinForms Screen.DeviceName);
    /// empty means the primary display. The overlay window and element coordinates move to
    /// this display when it changes.
    /// </summary>
    public string TargetDisplayDeviceName { get; set; } = "";

    /// <summary>Global: whether translations render under lyric lines on all lyrics elements.</summary>
    public bool ShowTranslation { get; set; } = true;

    /// <summary>Global: whether the app starts with Windows (registry Run key). Default off.</summary>
    public bool AutoStart { get; set; }

    /// <summary>
    /// Whether the default element set has been seeded into this config. Once true, the
    /// app never seeds again — so a user who deletes every element keeps an empty list
    /// across restarts.
    /// </summary>
    public bool Seeded { get; set; }

    public static AppConfig CreateDefault() => new();
}
