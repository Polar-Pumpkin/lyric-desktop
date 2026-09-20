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

    /// <summary>Audio-reactive dynamics participation; see <see cref="DynamicsMode"/>.</summary>
    public DynamicsMode DynamicsMode { get; set; } = DynamicsMode.FollowGlobal;

    /// <summary>Intensity multiplier (0..2) applied when <see cref="DynamicsMode"/> is <see cref="DynamicsMode.Custom"/>.</summary>
    public double DynamicsIntensity { get; set; } = 1.0;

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

/// <summary>
/// Spectrum element config: a bar visualizer of the system's live audio (WASAPI loopback,
/// see ADR 0002). The element box is freely resizable; bar count and gap are the layout
/// knobs and the per-bar width derives from them (AutoFill), so dragging the width
/// reshapes the bars. Spectrum renders no text and carries no font parameters.
/// </summary>
public sealed class SpectrumConfig : ElementConfig
{
    public const double DefaultWidth = 480;
    public const double DefaultHeight = 120;
    public const int DefaultBarCount = 48;
    public const double DefaultGap = 2;
    public const double DefaultBarRadius = 2;
    public const double DefaultMinBarHeight = 2;
    public const double DefaultSmoothing = Spectrum.SpectrumSmoother.DefaultSmoothing;
    public const double DefaultSensitivity = 1.0;
    public const int DefaultFps = 60;
    public const string DefaultBaseColor = "#FFFFFFFF";
    public const string DefaultGradientColor = "#FF7FD4FF";

    /// <summary>Bar counts the editor slider offers, and the bounds Normalize clamps to. Doubles so XAML sliders can bind them via x:Static. The ceiling stays well under the ~680 FFT bins in the 20 Hz–16 kHz span (2048-point FFT at 48 kHz), so every band can still peak its own bin.</summary>
    public const double MinBarCount = 8;
    public const double MaxBarCount = 256;

    /// <summary>Sensitivity gain bounds (linear factor); 1 is unity.</summary>
    public const double MinSensitivity = 0.25;
    public const double MaxSensitivity = 4.0;

    /// <summary>Refresh rates the editor offers, in fps (array so callers can IndexOf).</summary>
    public static readonly int[] AllowedFps = { 24, 30, 60 };

    public override ElementType Kind => ElementType.Spectrum;
    public override (double Width, double Height) SizeHint => (Width, Height);

    public SpectrumConfig()
    {
        // The spectrum is itself audio-reactive; stacking element dynamics on top of the
        // live bars would double-animate, so the default opts out (user can re-enable).
        DynamicsMode = DynamicsMode.Off;
    }

    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;

    /// <summary>Number of display bands; each bar renders one band.</summary>
    public int BarCount { get; set; } = DefaultBarCount;

    /// <summary>Gap between neighboring bars, in DIPs.</summary>
    public double Gap { get; set; } = DefaultGap;

    /// <summary>Corner radius rounding each bar's tip, in DIPs.</summary>
    public double BarRadius { get; set; } = DefaultBarRadius;

    /// <summary>Idle floor under each bar while audio is active, in DIPs.</summary>
    public double MinBarHeight { get; set; } = DefaultMinBarHeight;

    /// <summary>Direction bars grow from the element box; bars anchor at that edge.</summary>
    public SpectrumGrowth Growth { get; set; } = SpectrumGrowth.Up;

    /// <summary>Whether bars render mirrored around the axis perpendicular to <see cref="Growth"/>.</summary>
    public bool Mirror { get; set; }

    /// <summary>Bar color for the low-frequency end (and everywhere when no gradient).</summary>
    public string BaseColor { get; set; } = DefaultBaseColor;

    /// <summary>Whether color transitions toward <see cref="GradientColor"/> along the frequency axis.</summary>
    public bool UseGradient { get; set; }

    /// <summary>Bar color for the high-frequency end when <see cref="UseGradient"/> is on.</summary>
    public string GradientColor { get; set; } = DefaultGradientColor;

    /// <summary>Decay tail of falling bars in [0, 1]; 0 follows instantly.</summary>
    public double Smoothing { get; set; } = DefaultSmoothing;

    /// <summary>Linear input gain on the analyzed audio (0.25..4); 1 is unity.</summary>
    public double Sensitivity { get; set; } = DefaultSensitivity;

    /// <summary>Bar update rate in fps; one of <see cref="AllowedFps"/>.</summary>
    public int Fps { get; set; } = DefaultFps;
}
