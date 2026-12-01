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
    public VolumeProps()
    {
        Parts = new() { new(PartKind.VolumeIcon, PartPlacement.Left), new(PartKind.VolumePercent, PartPlacement.Right) };
    }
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
