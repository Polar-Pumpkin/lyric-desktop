using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using LyricOverlay.Core.Configuration;

namespace LyricOverlay.App;

/// <summary>
/// Shared rendering shell for ratio display elements (progress, volume): the bar and ring
/// content grids with per-anchor text rows, the same-hue gradient fills, the 18% semi-
/// transparent same-color track and the 12 o'clock clockwise ring arc. Row text comes from
/// the pure <see cref="RatioDisplayLayout"/> planners; subclasses only draw.
/// </summary>
public abstract class RatioDisplayVisualBase<TConfig> : OverlayVisual<TConfig>
    where TConfig : RatioDisplayConfig
{
    protected const double BarHeight = 4;
    protected const double TrackAlpha = 0.18;
    protected const double FillStartAlpha = 0.45;

    /// <summary>Icon glyphs come from Segoe MDL2 Assets; only rows carrying the glyph use this font.</summary>
    protected static readonly FontFamily IconFontFamily = new("Segoe MDL2 Assets");

    protected readonly Grid BarContent;
    protected readonly StrokedTextBlock BarTopText;
    protected readonly StrokedTextBlock BarLeftText;
    protected readonly StrokedTextBlock BarRightText;
    protected readonly StrokedTextBlock BarBottomText;
    protected readonly Border BarTrack;
    protected readonly Border BarFill;

    protected readonly Grid RingContent;
    protected readonly StrokedTextBlock RingTopText;
    protected readonly StrokedTextBlock RingLeftText;
    protected readonly StrokedTextBlock RingRightText;
    protected readonly StrokedTextBlock RingBottomText;
    protected readonly Grid RingBox;
    protected readonly StrokedTextBlock RingCenterText;
    protected readonly Path RingTrack;
    protected readonly Path RingFill;

    protected RatioDisplayVisualBase(TConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        BarContent = BuildBarContent(
            out var barTop, out var barLeft, out var barRight, out var barBottom, out var barTrack, out var barFill);
        BarTopText = barTop;
        BarLeftText = barLeft;
        BarRightText = barRight;
        BarBottomText = barBottom;
        BarTrack = barTrack;
        BarFill = barFill;

        RingContent = BuildRingContent(
            out var ringTop, out var ringLeft, out var ringRight, out var ringBottom,
            out var ringBox, out var ringCenter, out var ringTrack, out var ringFill);
        RingTopText = ringTop;
        RingLeftText = ringLeft;
        RingRightText = ringRight;
        RingBottomText = ringBottom;
        RingBox = ringBox;
        RingCenterText = ringCenter;
        RingTrack = ringTrack;
        RingFill = ringFill;

        var host = new Grid();
        host.Children.Add(BarContent);
        host.Children.Add(RingContent);
        AttachContent(host);
    }

    /// <summary>
    /// Applies every shared ratio display property: row fonts/colors, per-anchor spacing,
    /// bar geometry and fill gradients, ring geometry, and the style-driven content switch.
    /// </summary>
    protected void ApplyRatioDisplayConfig()
    {
        var config = Config;
        var family = BuildFontFamily(config);
        var color = ((SolidColorBrush)ParseColor(config.FontColor)).Color;

        foreach (var text in AllRowTextBlocks())
        {
            text.FontFamily = family;
            text.FontWeight = BuildFontWeight(config);
            text.FontStyle = BuildFontStyle(config);
            text.FontSize = config.FontSize;
            text.Foreground = ParseColor(config.FontColor);
            ApplyTextOutline(text);
        }

        var spacing = config.TextSpacing;
        BarTopText.Margin = new Thickness(0, 0, 0, spacing);
        BarBottomText.Margin = new Thickness(0, spacing, 0, 0);
        BarLeftText.Margin = new Thickness(0, 0, spacing, 0);
        BarRightText.Margin = new Thickness(spacing, 0, 0, 0);
        RingTopText.Margin = new Thickness(0, 0, 0, spacing);
        RingBottomText.Margin = new Thickness(0, spacing, 0, 0);
        RingLeftText.Margin = new Thickness(0, 0, spacing, 0);
        RingRightText.Margin = new Thickness(spacing, 0, 0, 0);

        var width = Math.Max(config.BarWidth, ElementResizePolicy.MinBarWidth);
        BarTrack.Width = width;
        BarTrack.Background = new SolidColorBrush(Color.FromArgb((byte)(TrackAlpha * 255), color.R, color.G, color.B));
        BarFill.Background = BuildGradient(color, out var barHighlight);
        BarHighlightStop = barHighlight;

        var diameter = config.RingDiameter;
        var thickness = config.RingThickness;
        RingBox.Width = diameter;
        RingBox.Height = diameter;
        RingCenterText.MaxWidth = Math.Max(0, diameter - 2 * thickness - 12);
        RingTrack.Width = diameter;
        RingTrack.Height = diameter;
        RingFill.Width = diameter;
        RingFill.Height = diameter;
        RingTrack.StrokeThickness = thickness;
        RingFill.StrokeThickness = thickness;
        RingTrack.Stroke = new SolidColorBrush(Color.FromArgb((byte)(TrackAlpha * 255), color.R, color.G, color.B));
        RingFill.Stroke = BuildRingGradient(color, diameter, out var ringHighlight);
        RingHighlightStop = ringHighlight;
        RingTrack.Data = BuildRingArc(1, diameter, thickness);

        var isRing = config.Style == RatioDisplayStyle.Ring;
        BarContent.Visibility = isRing ? Visibility.Collapsed : Visibility.Visible;
        RingContent.Visibility = isRing ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Sub-pixel width change below this counts as the same picture.</summary>
    private const double FillWidthEpsilon = 0.25;

    /// <summary>Last fill width applied by <see cref="UpdateBarFillWidth"/>; NaN until the first write
    /// (the Border's own Width is unset/NaN, so it cannot serve as the comparison base).</summary>
    private double _appliedFillWidth = double.NaN;

    /// <summary>Refreshes the bar fill width for the current ratio; only meaningful when the track is visible.</summary>
    protected void UpdateBarFillWidth(double ratio)
    {
        if (BarTrack.Visibility == Visibility.Visible)
        {
            // Sub-pixel gate: rewriting the same fill width every frame would dirty the
            // element (and re-composite the whole overlay) for no visible change.
            var width = ratio * BarTrack.Width;
            if (double.IsNaN(_appliedFillWidth) || Math.Abs(_appliedFillWidth - width) >= FillWidthEpsilon)
            {
                BarFill.Width = width;
                _appliedFillWidth = width;
            }
        }
    }

    private double _arcRatio = double.NaN;
    private double _arcDiameter = double.NaN;
    private double _arcThickness = double.NaN;

    /// <summary>Ratio change below this counts as the same picture (sub-half-pixel of arc length).</summary>
    private const double ArcRatioEpsilon = 0.001;

    /// <summary>
    /// Refreshes the ring fill arc for the current ratio, rebuilding the geometry only when
    /// the ratio or the geometry actually changed: assigning a fresh <see cref="PathGeometry"/>
    /// unconditionally (the frame hook's old path) dirties the element every frame even when
    /// the arc is frozen — pause, or a slow ratio — which is the dominant per-frame cost of
    /// these elements.
    /// </summary>
    protected void UpdateRingFill(double ratio, double diameter, double thickness)
    {
        if (Math.Abs(ratio - _arcRatio) < ArcRatioEpsilon
            && diameter.Equals(_arcDiameter)
            && thickness.Equals(_arcThickness))
        {
            return;
        }

        _arcRatio = ratio;
        _arcDiameter = diameter;
        _arcThickness = thickness;
        RingFill.Data = BuildRingArc(ratio, diameter, thickness);
    }

    /// <summary>
    /// Sets a volume row's content: rows mixing the Segoe MDL2 icon glyph with element-font
    /// text go through inlines (and skip the outline, whose single-font geometry would not
    /// match the icon); plain text rows use <see cref="Text"/> and keep the outline.
    /// </summary>
    protected void SetVolumeRow(StrokedTextBlock block, string? text, string iconGlyph)
    {
        if (text is null)
        {
            block.Visibility = Visibility.Collapsed;
            return;
        }

        var iconIndex = text.IndexOf(iconGlyph, StringComparison.Ordinal);
        if (iconIndex < 0)
        {
            block.Text = text;
            block.Visibility = Visibility.Visible;
            return;
        }

        block.Inlines.Clear();
        if (iconIndex > 0)
        {
            block.Inlines.Add(new Run(text[..iconIndex]));
        }

        block.Inlines.Add(new Run(iconGlyph) { FontFamily = IconFontFamily });
        var afterIcon = iconIndex + iconGlyph.Length;
        if (afterIcon < text.Length)
        {
            block.Inlines.Add(new Run(text[afterIcon..]));
        }

        block.Visibility = Visibility.Visible;
    }

    private IEnumerable<StrokedTextBlock> AllRowTextBlocks()
    {
        yield return BarTopText;
        yield return BarLeftText;
        yield return BarRightText;
        yield return BarBottomText;
        yield return RingTopText;
        yield return RingLeftText;
        yield return RingRightText;
        yield return RingBottomText;
        yield return RingCenterText;
    }

    /// <summary>Bar-style content: top row, bar with left/right rows flush at its ends, bottom row.</summary>
    private static Grid BuildBarContent(
        out StrokedTextBlock topText, out StrokedTextBlock leftText, out StrokedTextBlock rightText, out StrokedTextBlock bottomText,
        out Border track, out Border fill)
    {
        topText = NewText(HorizontalAlignment.Center);
        leftText = NewText(HorizontalAlignment.Left, VerticalAlignment.Center);
        rightText = NewText(HorizontalAlignment.Right, VerticalAlignment.Center);
        bottomText = NewText(HorizontalAlignment.Center);
        fill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(BarHeight / 2),
        };
        track = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Height = BarHeight,
            CornerRadius = new CornerRadius(BarHeight / 2),
            Child = fill,
        };
        return BuildRowFrame(topText, BuildMiddleBand(leftText, track, rightText), bottomText);
    }

    /// <summary>Ring-style content: top row, ring with left/right rows, center overlay, bottom row.</summary>
    private static Grid BuildRingContent(
        out StrokedTextBlock topText, out StrokedTextBlock leftText, out StrokedTextBlock rightText, out StrokedTextBlock bottomText,
        out Grid box, out StrokedTextBlock centerText, out Path track, out Path fill)
    {
        topText = NewText(HorizontalAlignment.Center);
        leftText = NewText(HorizontalAlignment.Left, VerticalAlignment.Center);
        rightText = NewText(HorizontalAlignment.Right, VerticalAlignment.Center);
        bottomText = NewText(HorizontalAlignment.Center);
        centerText = NewText(HorizontalAlignment.Center, VerticalAlignment.Center);
        track = NewRingPath();
        fill = NewRingPath();
        box = new Grid();
        box.Children.Add(track);
        box.Children.Add(fill);
        box.Children.Add(centerText);
        return BuildRowFrame(topText, BuildMiddleBand(leftText, box, rightText), bottomText);
    }

    /// <summary>Vertical frame shared by both styles: centered top row, middle band, centered bottom row.</summary>
    private static Grid BuildRowFrame(UIElement top, UIElement middle, UIElement bottom)
    {
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(top, 0);
        Grid.SetRow(middle, 1);
        Grid.SetRow(bottom, 2);
        content.Children.Add(top);
        content.Children.Add(middle);
        content.Children.Add(bottom);
        return content;
    }

    /// <summary>Middle band shared by both styles: flush left/right pieces around a centered star column.</summary>
    private static Grid BuildMiddleBand(UIElement left, UIElement middle, UIElement right)
    {
        var band = new Grid();
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(left, 0);
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(right, 2);
        band.Children.Add(left);
        band.Children.Add(middle);
        band.Children.Add(right);
        return band;
    }

    protected static StrokedTextBlock NewText(HorizontalAlignment horizontal, VerticalAlignment? vertical = null)
        => new()
        {
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical ?? VerticalAlignment.Top,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
    /// <summary>
    /// Ring stroke path. Its Width/Height are pinned to the ring diameter in
    /// <see cref="ApplyRatioDisplayConfig"/> so the layout slot always equals the ring box: a
    /// path with no explicit size is sized to its geometry's bounds, so a partial arc would be
    /// centered with a shifted origin and drift away from the track as its bounds shrink.
    /// </summary>
    private static Path NewRingPath() => new()
    {
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    protected static void SetRow(StrokedTextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Same-hue horizontal gradient over the bar fill's own bounds, matching the legacy bar look. Carries a movable highlight stop for the audio-reactive sheen.</summary>
    private static LinearGradientBrush BuildGradient(Color color, out GradientStop highlightStop)
    {
        highlightStop = NewHighlightStop(color);
        return new LinearGradientBrush(
            new GradientStopCollection { NewStartStop(color), highlightStop, NewEndStop(color) },
            new Point(0, 0),
            new Point(1, 0));
    }

    /// <summary>
    /// Same-hue horizontal gradient mapped absolutely across the ring box, so the arc's hue
    /// stays stable while the fill grows instead of rescaling with the arc's bounds.
    /// Carries a movable highlight stop for the audio-reactive sheen.
    /// </summary>
    private static LinearGradientBrush BuildRingGradient(Color color, double diameter, out GradientStop highlightStop)
    {
        highlightStop = NewHighlightStop(color);
        return new LinearGradientBrush(
            new GradientStopCollection { NewStartStop(color), highlightStop, NewEndStop(color) },
            new Point(0, 0),
            new Point(diameter, 0))
        {
            MappingMode = BrushMappingMode.Absolute,
        };
    }

    private static GradientStop NewStartStop(Color color)
        => new(Color.FromArgb((byte)(FillStartAlpha * 255), color.R, color.G, color.B), 0);

    private static GradientStop NewEndStop(Color color) => new(color, 1);

    /// <summary>The audio-reactive sheen: a whiter tint of the fill hue, parked invisible at offset 0.</summary>
    private static GradientStop NewHighlightStop(Color color) => new(
        BlendTowardWhite(color, SheenWhiteness) with { A = 0 },
        0);

    private const double SheenWhiteness = 0.55;

    /// <summary>Sheen strength below this parks the highlight invisible instead of dirtying the gradient.</summary>
    private const double SheenMinStrength = 0.01;

    /// <summary>Highlight stops inside the bar and ring fill gradients; null until <see cref="ApplyRatioDisplayConfig"/> built them.</summary>
    protected GradientStop? BarHighlightStop { get; private set; }

    protected GradientStop? RingHighlightStop { get; private set; }

    /// <summary>
    /// Moves the audio-reactive sheen along the bar/ring gradient: position in [0, 1],
    /// strength in [0, 1] as the sheen's opacity (0 parks it invisible at offset 0).
    /// </summary>
    protected void ApplySheen(double position, double strength)
    {
        SetSheen(BarHighlightStop, position, strength);
        SetSheen(RingHighlightStop, position, strength);
    }

    private static void SetSheen(GradientStop? stop, double position, double strength)
    {
        if (stop is null)
        {
            return;
        }

        if (strength <= SheenMinStrength)
        {
            stop.Offset = 0;
            stop.Color = Color.FromArgb(0, stop.Color.R, stop.Color.G, stop.Color.B);
            return;
        }

        stop.Offset = Math.Clamp(position, 0.0, 1.0);
        stop.Color = Color.FromArgb((byte)Math.Round(255 * Math.Clamp(strength, 0.0, 1.0) * 0.8), stop.Color.R, stop.Color.G, stop.Color.B);
    }

    /// <summary>
    /// Arc geometry from 12 o'clock filling clockwise by the ratio; null when nothing is
    /// filled. The stroke centerline sits on radius <c>(diameter - thickness) / 2</c> so
    /// the ring fits inside the diameter square.
    /// </summary>
    protected static Geometry? BuildRingArc(double ratio, double diameter, double thickness)
    {
        if (ratio <= 0)
        {
            return null;
        }

        var radius = Math.Max(1, (diameter - thickness) / 2);
        var center = new Point(diameter / 2, diameter / 2);
        var start = new Point(center.X, center.Y - radius);
        var figure = new PathFigure { StartPoint = start, IsClosed = false, IsFilled = false };
        if (ratio >= 1)
        {
            var bottom = new Point(center.X, center.Y + radius);
            figure.Segments.Add(new ArcSegment(bottom, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new ArcSegment(start, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
        }
        else
        {
            var angle = ratio * 2 * Math.PI;
            var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, ratio > 0.5, SweepDirection.Clockwise, true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
