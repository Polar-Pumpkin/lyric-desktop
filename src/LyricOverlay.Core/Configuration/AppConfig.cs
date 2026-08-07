namespace LyricOverlay.Core.Configuration;

public static class ElementTypes
{
    public const string Cover = "Cover";
    public const string TitleArtist = "TitleArtist";
    public const string Progress = "Progress";
    public const string VerticalLyrics = "VerticalLyrics";
    public const string KaraokeLine = "KaraokeLine";
}

/// <summary>
/// One overlay element instance. Same type may appear multiple times; the overlay
/// layout and display properties are all derived from these fields.
/// </summary>
public sealed class ElementConfig
{
    internal const string DefaultFontFamily = "Microsoft YaHei UI";
    internal const string DefaultFontColor = "#FFFFFFFF";
    public const double DefaultLineSpacing = 14;
    public const string DefaultAlignment = "Center";
    public const double DefaultMaxWidth = 1600;
    public const double DefaultCurrentLineScale = 1.15;

    /// <summary>Karaoke only: default fill color of the swept (completed) part of the line.</summary>
    public const string DefaultKaraokeColor = "#FFFFB300";

    /// <summary>Karaoke only: default color of the not-yet-swept part of the line.</summary>
    public const string DefaultKaraokeRemainingColor = "#FFFFFFFF";

    /// <summary>Karaoke only: default line-change transition.</summary>
    public const string DefaultKaraokeTransition = "Fade";

    /// <summary>Progress only: default width of the optional progress bar, in DIPs.</summary>
    public const double DefaultBarWidth = 400;

    /// <summary>Cover only: default square size in DIPs.</summary>
    public const double DefaultCoverSize = 220;

    /// <summary>Vertical lyrics only: default viewport height in DIPs.</summary>
    public const double DefaultViewportHeight = 560;

    /// <summary>Title+artist only: default region width in DIPs (0 means hug the text).</summary>
    public const double DefaultTitleWidth = 800;

    public string Id { get; set; } = "";
    public string Type { get; set; } = ElementTypes.TitleArtist;
    public bool Visible { get; set; } = true;
    public double X { get; set; }
    public double Y { get; set; }
    public double Opacity { get; set; } = 1.0;
    public string FontFamily { get; set; } = DefaultFontFamily;

    /// <summary>Fallback font for Chinese/CJK glyphs; empty means the element font renders everything.</summary>
    public string ChineseFontFamily { get; set; } = "";

    /// <summary>"Normal", "Light", "SemiBold", or "Bold".</summary>
    public string FontWeight { get; set; } = "Normal";

    /// <summary>"Normal" or "Italic".</summary>
    public string FontStyle { get; set; } = "Normal";

    public double FontSize { get; set; } = 28;
    public string FontColor { get; set; } = DefaultFontColor;

    /// <summary>Element size in DIPs; 0 means the type's default size.
    /// Vertical lyrics: the viewport height. Title+artist: the text region width.</summary>
    public double Width { get; set; }

    /// <summary>Element size in DIPs; 0 means the type's default size.
    /// Vertical lyrics: the viewport height.</summary>
    public double Height { get; set; }

    /// <summary>Progress only: whether the thin progress bar renders below the time text.</summary>
    public bool ShowProgressBar { get; set; } = true;

    /// <summary>Progress only: width of the progress bar in DIPs.</summary>
    public double BarWidth { get; set; } = DefaultBarWidth;

    /// <summary>Vertical lyrics only: spacing between lyric rows, in DIPs.</summary>
    public double LineSpacing { get; set; } = DefaultLineSpacing;

    /// <summary>Vertical lyrics / karaoke / title+artist: "Left", "Center", or "Right".
    /// Lyrics and title+artist align the text; karaoke sets the sweep direction.</summary>
    public string Alignment { get; set; } = DefaultAlignment;

    /// <summary>Vertical lyrics: max lyric width in DIPs (text wraps beyond this).
    /// Karaoke: max line width before truncation.</summary>
    public double MaxWidth { get; set; } = DefaultMaxWidth;

    /// <summary>Vertical lyrics only: whether translations render under the current line.</summary>
    public bool ShowTranslation { get; set; } = true;

    /// <summary>Vertical lyrics only: scale factor of the current line relative to other lines.</summary>
    public double CurrentLineScale { get; set; } = DefaultCurrentLineScale;

    /// <summary>Karaoke only: fill color of the swept (completed) part of the line.</summary>
    public string KaraokeColor { get; set; } = DefaultKaraokeColor;

    /// <summary>Karaoke only: color of the not-yet-swept part of the line.</summary>
    public string KaraokeRemainingColor { get; set; } = DefaultKaraokeRemainingColor;

    /// <summary>Karaoke only: line-change transition; "None", "Fade", "SlideUp", or "SlideLeft".</summary>
    public string KaraokeTransition { get; set; } = DefaultKaraokeTransition;
}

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
