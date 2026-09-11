using System.Text.Json.Serialization;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Base configuration of one overlay element instance: identity, position, visibility
/// and opacity — the parameters every element type shares. Concrete subclasses add only
/// the parameters their element type actually uses, so no element carries fields it
/// ignores. Instances of this base class itself represent unrecognized types (see
/// <see cref="ElementConfigConverter"/>), which are preserved but not rendered.
/// </summary>
public class ElementConfig
{
    public string Id { get; set; } = "";

    /// <summary>Optional user-facing instance name shown in the editor; empty falls back to the generated type label.</summary>
    public string Name { get; set; } = "";

    public bool Visible { get; set; } = true;
    public double X { get; set; }
    public double Y { get; set; }
    public double Opacity { get; set; } = 1.0;

    /// <summary>The element type this config instance belongs to; <see cref="ElementType.Unknown"/> for the base fallback.</summary>
    [JsonIgnore]
    public virtual ElementType Kind => ElementType.Unknown;

    /// <summary>
    /// The configured size used when migrating positions across displays; 0 means the
    /// dimension is content-driven and imposes no on-screen constraint.
    /// </summary>
    [JsonIgnore]
    public virtual (double Width, double Height) SizeHint => (0, 0);
}

/// <summary>
/// Text-rendering element config: the font family (with a Chinese fallback), weight,
/// style, size and color. Every element except the cover renders text.
/// </summary>
public class TextElementConfig : ElementConfig
{
    internal const string DefaultFontFamily = "Microsoft YaHei UI";
    internal const string DefaultFontColor = "#FFFFFFFF";

    public string FontFamily { get; set; } = DefaultFontFamily;

    /// <summary>Fallback font for Chinese/CJK glyphs; empty means the element font renders everything.</summary>
    public string ChineseFontFamily { get; set; } = "";

    /// <summary>"Normal", "Light", "SemiBold", or "Bold".</summary>
    public string FontWeight { get; set; } = "Normal";

    /// <summary>"Normal" or "Italic".</summary>
    public string FontStyle { get; set; } = "Normal";

    public double FontSize { get; set; } = 28;
    public string FontColor { get; set; } = DefaultFontColor;
}

/// <summary>
/// Aligned text element config: adds the horizontal alignment parameter. Title+artist,
/// multi-line lyrics and karaoke let the user pick the alignment; the progress time text
/// is fixed centered and does not carry it.
/// </summary>
public class AlignedTextElementConfig : TextElementConfig
{
    public ElementAlignment Alignment { get; set; } = ElementAlignment.Center;
}

/// <summary>
/// Lyrics-rendering element config: adds the max lyric width and the translation display
/// switch shared by the multi-line and karaoke lyrics elements.
/// </summary>
public class LyricsElementConfig : AlignedTextElementConfig
{
    public const double DefaultMaxWidth = 1600;

    /// <summary>Multi-line: max lyric width before text wraps. Karaoke: max line width before truncation.</summary>
    public double MaxWidth { get; set; } = DefaultMaxWidth;

    /// <summary>Whether translations render under the current line.</summary>
    public bool ShowTranslation { get; set; } = true;
}

/// <summary>Cover element config: a square image whose side is both dimensions.</summary>
public sealed class CoverConfig : ElementConfig
{
    /// <summary>Default square size in DIPs.</summary>
    public const double DefaultCoverSize = 220;

    public override ElementType Kind => ElementType.Cover;
    public override (double Width, double Height) SizeHint => (Width, Height);

    /// <summary>Square side in DIPs; 0 means the default size.</summary>
    public double Width { get; set; }

    /// <summary>Square side in DIPs; 0 means the default size.</summary>
    public double Height { get; set; }
}

/// <summary>Title+artist element config: two stacked text lines within a text region.</summary>
public sealed class TitleArtistConfig : AlignedTextElementConfig
{
    /// <summary>Default region width in DIPs (0 means hug the text).</summary>
    public const double DefaultTitleWidth = 800;

    public override ElementType Kind => ElementType.TitleArtist;
    public override (double Width, double Height) SizeHint => (Width, 0);

    /// <summary>Text region width in DIPs; 0 means the region hugs the text.</summary>
    public double Width { get; set; }

    /// <summary>Stack order of the two lines: title above artist (default) or artist above title.</summary>
    public TitleArtistLayout Layout { get; set; } = TitleArtistLayout.TitleFirst;
}

/// <summary>
/// Ratio display element config: the bar/ring render style and its geometry (bar width,
/// ring diameter/thickness, text spacing) shared by the progress and volume elements.
/// JSON field names and defaults stay identical to the former progress-only config, so
/// pre-upgrade archives load unchanged.
/// </summary>
public class RatioDisplayConfig : TextElementConfig
{
    /// <summary>Default width of the optional bar, in DIPs.</summary>
    public const double DefaultBarWidth = 400;

    /// <summary>Default ring diameter, in DIPs.</summary>
    public const double DefaultRingDiameter = 160;

    /// <summary>Default ring thickness, in DIPs.</summary>
    public const double DefaultRingThickness = 8;

    /// <summary>Default gap between the text rows and the bar/ring display, in DIPs.</summary>
    public const double DefaultTextSpacing = 8;

    /// <summary>Render style: bar, ring, or none (no bar/ring display); <see cref="RatioDisplayStyle.Wavy"/> is reserved and renders as bar.</summary>
    public RatioDisplayStyle Style { get; set; } = RatioDisplayStyle.Bar;

    /// <summary>Width of the bar in DIPs.</summary>
    public double BarWidth { get; set; } = DefaultBarWidth;

    /// <summary>Ring outer diameter in DIPs.</summary>
    public double RingDiameter { get; set; } = DefaultRingDiameter;

    /// <summary>Ring stroke thickness in DIPs.</summary>
    public double RingThickness { get; set; } = DefaultRingThickness;

    /// <summary>Gap between the text rows and the bar/ring display, in DIPs.</summary>
    public double TextSpacing { get; set; } = DefaultTextSpacing;
}

/// <summary>Progress element config: the time text plus an optional thin progress bar.</summary>
public sealed class ProgressConfig : RatioDisplayConfig
{
    public override ElementType Kind => ElementType.Progress;

    /// <summary>
    /// Legacy bar-visibility switch, superseded by <see cref="RatioDisplayConfig.Style"/> == <see cref="RatioDisplayStyle.None"/>.
    /// Kept so pre-upgrade configs load with their appearance intact; <see cref="ConfigStore"/> migrates
    /// hidden bars to the none style on load.
    /// </summary>
    public bool ShowProgressBar { get; set; } = true;

    /// <summary>Whether the elapsed-time piece renders.</summary>
    public bool ShowElapsedTime { get; set; } = true;

    /// <summary>Anchor of the elapsed-time piece.</summary>
    public PieceAnchor ElapsedTimeAnchor { get; set; } = PieceAnchor.Top;

    /// <summary>Whether the remaining-time piece renders.</summary>
    public bool ShowRemainingTime { get; set; }

    /// <summary>Anchor of the remaining-time piece.</summary>
    public PieceAnchor RemainingTimeAnchor { get; set; } = PieceAnchor.Right;

    /// <summary>Whether the total-duration piece renders.</summary>
    public bool ShowTotalTime { get; set; } = true;

    /// <summary>Anchor of the total-duration piece.</summary>
    public PieceAnchor TotalTimeAnchor { get; set; } = PieceAnchor.Top;

    /// <summary>Whether the percent piece renders.</summary>
    public bool ShowPercent { get; set; }

    /// <summary>Anchor of the percent piece.</summary>
    public PieceAnchor PercentAnchor { get; set; } = PieceAnchor.Right;
}

/// <summary>
/// Volume element config: two independently toggled/anchored pieces (the icon and the percent
/// text) around a ratio display of the system output volume. The icon always uses the system
/// Segoe MDL2 Assets glyphs and inherits the element font size and color; the percent text
/// uses the element's font parameters like every text piece.
/// </summary>
public sealed class VolumeConfig : RatioDisplayConfig
{
    public override ElementType Kind => ElementType.Volume;

    /// <summary>Whether the volume icon piece renders.</summary>
    public bool ShowIcon { get; set; } = true;

    /// <summary>Anchor of the icon piece.</summary>
    public PieceAnchor IconAnchor { get; set; } = PieceAnchor.Left;

    /// <summary>Whether the percent text piece renders.</summary>
    public bool ShowPercent { get; set; } = true;

    /// <summary>Anchor of the percent text piece.</summary>
    public PieceAnchor PercentAnchor { get; set; } = PieceAnchor.Top;
}

/// <summary>Multi-line lyrics element config: Apple Music style scrolling lyric viewport.</summary>
public sealed class VerticalLyricsConfig : LyricsElementConfig
{
    public const double DefaultLineSpacing = 14;
    public const double DefaultViewportHeight = 560;
    public const double DefaultCurrentLineScale = 1.15;

    public override ElementType Kind => ElementType.VerticalLyrics;
    public override (double Width, double Height) SizeHint => (0, Height);

    /// <summary>Visible viewport height in DIPs; 0 means the default.</summary>
    public double Height { get; set; }

    /// <summary>Spacing between lyric rows, in DIPs.</summary>
    public double LineSpacing { get; set; } = DefaultLineSpacing;

    /// <summary>Scale factor of the current line relative to other lines.</summary>
    public double CurrentLineScale { get; set; } = DefaultCurrentLineScale;
}

/// <summary>Karaoke element config: a single swept line with its own colors and transition.</summary>
public sealed class KaraokeLineConfig : LyricsElementConfig
{
    /// <summary>Default fill color of the swept (completed) part of the line.</summary>
    public const string DefaultKaraokeColor = "#FFFFB300";

    /// <summary>Default color of the not-yet-swept part of the line.</summary>
    public const string DefaultKaraokeRemainingColor = "#FFFFFFFF";

    public override ElementType Kind => ElementType.KaraokeLine;

    /// <summary>Fill color of the swept (completed) part of the line.</summary>
    public string KaraokeColor { get; set; } = DefaultKaraokeColor;

    /// <summary>Color of the not-yet-swept part of the line.</summary>
    public string KaraokeRemainingColor { get; set; } = DefaultKaraokeRemainingColor;

    /// <summary>Sweep (fill) direction, independent of <see cref="AlignedTextElementConfig.Alignment"/>.</summary>
    public KaraokeSweepDirection KaraokeSweepDirection { get; set; } = KaraokeSweepDirection.FollowAlignment;

    /// <summary>Line-change transition.</summary>
    public KaraokeTransition KaraokeTransition { get; set; } = KaraokeTransition.Fade;
}
