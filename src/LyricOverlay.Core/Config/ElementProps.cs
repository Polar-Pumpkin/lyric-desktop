namespace LyricOverlay.Core.Config;

/// <summary>Type-specific parameters. Colors and fonts accept literals or theme tokens (<c>@text</c>, <c>@font</c>…).</summary>
public abstract class ElementProps
{
}

public sealed class UnknownProps : ElementProps
{
}

public abstract class TextProps : ElementProps
{
    public string Font { get; set; } = "@font";
    public string ChineseFont { get; set; } = "@chineseFont";
    public TextWeight Weight { get; set; } = TextWeight.Normal;
    public bool Italic { get; set; }
    public double FontSize { get; set; } = 28;
    public string Color { get; set; } = "@text";
    public TextAlign Align { get; set; } = TextAlign.Center;
}

public sealed class CoverProps : ElementProps
{
    public double CornerRadius { get; set; } = 12;
}

public sealed class TitleArtistProps : TextProps
{
    public TitleOrder Order { get; set; } = TitleOrder.TitleFirst;
    public string ArtistColor { get; set; } = "@textSecondary";
    public double ArtistScale { get; set; } = 0.7;
}

public sealed class LyricsProps : TextProps
{
    public SecondaryLineMode Secondary { get; set; } = SecondaryLineMode.Translation;
    public string SecondaryColor { get; set; } = "@textSecondary";
    public double LineSpacing { get; set; } = 14;
    public double CurrentLineScale { get; set; } = 1.15;
    public string HighlightColor { get; set; } = "@accent";
    public double InactiveOpacity { get; set; } = 0.55;
}

public sealed class KaraokeProps : TextProps
{
    public SecondaryLineMode Secondary { get; set; } = SecondaryLineMode.Translation;
    public string SecondaryColor { get; set; } = "@textSecondary";
    public string FillColor { get; set; } = "@karaokeFill";
    public string RemainingColor { get; set; } = "@karaokeRemaining";
    public SweepDirection Sweep { get; set; } = SweepDirection.Auto;
    public LineTransition Transition { get; set; } = LineTransition.Fade;
}

public sealed class Part
{
    public PartKind Kind { get; set; }
    public PartPlacement Placement { get; set; }

    public Part()
    {
    }

    public Part(PartKind kind, PartPlacement placement)
    {
        Kind = kind;
        Placement = placement;
    }
}

/// <summary>Bar or ring showing a 0..1 ratio. Bar length / ring diameter is the element frame width.</summary>
public abstract class RatioProps : TextProps
{
    public RatioStyle Style { get; set; } = RatioStyle.Bar;
    public double Thickness { get; set; } = 6;
    public double TextSpacing { get; set; } = 8;
    public string BarColor { get; set; } = "@accent";
    public List<Part> Parts { get; set; } = new();

    protected RatioProps()
    {
        FontSize = 16;
    }
}

public sealed class ProgressProps : RatioProps
{
    public ProgressProps()
    {
        Parts = new() { new(PartKind.Elapsed, PartPlacement.Top), new(PartKind.Total, PartPlacement.Top) };
    }
}

public sealed class VolumeProps : RatioProps
{
    public const double DefaultWheelStep = 0.02;
    public const double MaxWheelStep = 0.2;

    /// <summary>Level change per wheel notch while the cursor is over the element; 0 disables wheel adjust.</summary>
    public double WheelStep { get; set; } = DefaultWheelStep;

    /// <summary>Clicking the volume icon toggles the endpoint mute.</summary>
    public bool ClickIconToMute { get; set; } = true;

    public VolumeProps()
    {
        Parts = new() { new(PartKind.VolumeIcon, PartPlacement.Left), new(PartKind.VolumePercent, PartPlacement.Right) };
    }
}

/// <summary>时钟元素: local time with an optional date line.</summary>
public sealed class ClockProps : TextProps
{
    public ClockFormat Format { get; set; } = ClockFormat.H24;
    public string CustomFormat { get; set; } = "HH:mm";
    public bool ShowDate { get; set; }
    public string DateFormat { get; set; } = "yyyy-MM-dd ddd";
    public string DateColor { get; set; } = "@textSecondary";
    public double DateScale { get; set; } = 0.5;

    public ClockProps()
    {
        FontSize = 40;
    }
}

/// <summary>媒体控制元素: an ordered row/column of 媒体按钮 acting on the 系统媒体会话 (ADR 0005).</summary>
public sealed class MediaControlsProps : ElementProps
{
    [System.Text.Json.Serialization.JsonConverter(typeof(MediaButtonListConverter))]
    public List<MediaButtonKind> Buttons { get; set; } = new() { MediaButtonKind.Previous, MediaButtonKind.PlayPause, MediaButtonKind.Next };
    public MediaOrientation Orientation { get; set; } = MediaOrientation.Horizontal;
    /// <summary>Where the button group sits horizontally inside the frame.</summary>
    public HorizontalAlign HorizontalAlign { get; set; } = HorizontalAlign.Center;
    /// <summary>Where the button group sits vertically inside the frame (needs a frame height above the content).</summary>
    public VerticalAlign VerticalAlign { get; set; } = VerticalAlign.Center;
    public double ButtonSize { get; set; } = 36;
    public double Spacing { get; set; } = 12;
    public string Color { get; set; } = "@text";
    public string HoverColor { get; set; } = "@accent";
}

public sealed class SpectrumProps : ElementProps
{
    public const int MinBarCount = 8;
    public const int MaxBarCount = 256;

    public int BarCount { get; set; } = 48;
    public double Gap { get; set; } = 2;
    public double BarRadius { get; set; } = 2;
    public double MinBarHeight { get; set; } = 2;
    public SpectrumGrowth Growth { get; set; } = SpectrumGrowth.Up;
    public bool Mirror { get; set; }
    public string Color { get; set; } = "@text";
    public bool UseGradient { get; set; } = true;
    public string GradientColor { get; set; } = "@accent";
    public double Smoothing { get; set; } = 0.6;
    public double Sensitivity { get; set; } = 1.0;
    public int Fps { get; set; } = 60;
}
