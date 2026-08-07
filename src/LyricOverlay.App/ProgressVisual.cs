using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.App;

/// <summary>
/// Playback progress element: up to four time pieces (elapsed, remaining, total, percent)
/// placed at configurable anchors around a progress display. Bar style renders a thin
/// rounded bar whose fill is a same-hue gradient of the element's font color; ring style
/// renders a circle starting at 12 o'clock and filling clockwise, with a semi-transparent
/// same-color track and a same-hue gradient arc. The text rows come from the pure
/// <see cref="ProgressLayout"/> planner; this class only draws them. Everything updates
/// per frame from the extrapolated playback position, so the ratio corrects immediately
/// after a seek and freezes on pause.
/// </summary>
public sealed class ProgressVisual : OverlayVisual<ProgressConfig>
{
    private const double BarHeight = 4;
    private const double TrackAlpha = 0.18;
    private const double FillStartAlpha = 0.45;

    private readonly Grid _barContent;
    private readonly TextBlock _barTopText;
    private readonly TextBlock _barLeftText;
    private readonly TextBlock _barRightText;
    private readonly TextBlock _barBottomText;
    private readonly Border _barTrack;
    private readonly Border _barFill;

    private readonly Grid _ringContent;
    private readonly TextBlock _ringTopText;
    private readonly TextBlock _ringLeftText;
    private readonly TextBlock _ringRightText;
    private readonly TextBlock _ringBottomText;
    private readonly Grid _ringBox;
    private readonly TextBlock _ringCenterText;
    private readonly Path _ringTrack;
    private readonly Path _ringFill;

    public ProgressVisual(ProgressConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        _barContent = BuildBarContent(
            out _barTopText, out _barLeftText, out _barRightText, out _barBottomText, out _barTrack, out _barFill);
        _ringContent = BuildRingContent(
            out _ringTopText, out _ringLeftText, out _ringRightText, out _ringBottomText,
            out _ringBox, out _ringCenterText, out _ringTrack, out _ringFill);
        var host = new Grid();
        host.Children.Add(_barContent);
        host.Children.Add(_ringContent);
        AttachContent(host);
    }

    public override string DisplayName => $"进度（{Config.Id}）";

    public override bool HasContent => true;

    /// <summary>Frame hook: refreshes the piece rows and the progress fill ratio.</summary>
    public void UpdateFrame(double positionSeconds, double durationSeconds)
    {
        var plan = ProgressLayout.Plan(Config, positionSeconds, durationSeconds);
        var ratio = ProgressTime.Ratio(positionSeconds, durationSeconds);

        if (Config.Style == ProgressStyle.Ring)
        {
            SetRow(_ringTopText, plan.TopRow);
            SetRow(_ringBottomText, plan.BottomRow);
            SetRow(_ringLeftText, plan.LeftRow);
            SetRow(_ringRightText, plan.RightRow);
            SetRow(_ringCenterText, plan.CenterRow);
            _ringFill.Data = BuildRingArc(ratio, Config.RingDiameter, Config.RingThickness);
        }
        else
        {
            SetRow(_barTopText, plan.PlainTextRow ?? plan.TopRow);
            SetRow(_barBottomText, plan.BottomRow);
            SetRow(_barLeftText, plan.LeftRow);
            SetRow(_barRightText, plan.RightRow);
            _barTrack.Visibility = plan.IsPlainText ? Visibility.Collapsed : Visibility.Visible;
            if (_barTrack.Visibility == Visibility.Visible)
            {
                _barFill.Width = ratio * _barTrack.Width;
            }
        }
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var family = BuildFontFamily(Config);
        var color = ((SolidColorBrush)ParseColor(Config.FontColor)).Color;

        foreach (var text in new[]
                 {
                     _barTopText, _barLeftText, _barRightText, _barBottomText,
                     _ringTopText, _ringLeftText, _ringRightText, _ringBottomText, _ringCenterText,
                 })
        {
            text.FontFamily = family;
            text.FontWeight = BuildFontWeight(Config);
            text.FontStyle = BuildFontStyle(Config);
            text.FontSize = Config.FontSize;
            text.Foreground = ParseColor(Config.FontColor);
        }

        var spacing = Config.TextSpacing;
        _barTopText.Margin = new Thickness(0, 0, 0, spacing);
        _barBottomText.Margin = new Thickness(0, spacing, 0, 0);
        _barLeftText.Margin = new Thickness(0, 0, spacing, 0);
        _barRightText.Margin = new Thickness(spacing, 0, 0, 0);
        _ringTopText.Margin = new Thickness(0, 0, 0, spacing);
        _ringBottomText.Margin = new Thickness(0, spacing, 0, 0);
        _ringLeftText.Margin = new Thickness(0, 0, spacing, 0);
        _ringRightText.Margin = new Thickness(spacing, 0, 0, 0);

        var width = Math.Max(Config.BarWidth, ElementResizePolicy.MinBarWidth);
        _barTrack.Width = width;
        _barTrack.Background = new SolidColorBrush(Color.FromArgb((byte)(TrackAlpha * 255), color.R, color.G, color.B));
        _barFill.Background = BuildGradient(color);

        var diameter = Config.RingDiameter;
        var thickness = Config.RingThickness;
        _ringBox.Width = diameter;
        _ringBox.Height = diameter;
        _ringCenterText.MaxWidth = Math.Max(0, diameter - 2 * thickness - 12);
        _ringTrack.Width = diameter;
        _ringTrack.Height = diameter;
        _ringFill.Width = diameter;
        _ringFill.Height = diameter;
        _ringTrack.StrokeThickness = thickness;
        _ringFill.StrokeThickness = thickness;
        _ringTrack.Stroke = new SolidColorBrush(Color.FromArgb((byte)(TrackAlpha * 255), color.R, color.G, color.B));
        _ringFill.Stroke = BuildRingGradient(color, diameter);
        _ringTrack.Data = BuildRingArc(1, diameter, thickness);

        var isRing = Config.Style == ProgressStyle.Ring;
        _barContent.Visibility = isRing ? Visibility.Collapsed : Visibility.Visible;
        _ringContent.Visibility = isRing ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Bar-style content: top row, bar with left/right rows flush at its ends, bottom row.</summary>
    private static Grid BuildBarContent(
        out TextBlock topText, out TextBlock leftText, out TextBlock rightText, out TextBlock bottomText,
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
        out TextBlock topText, out TextBlock leftText, out TextBlock rightText, out TextBlock bottomText,
        out Grid box, out TextBlock centerText, out Path track, out Path fill)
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

    private static TextBlock NewText(HorizontalAlignment horizontal, VerticalAlignment? vertical = null) => new()
    {
        HorizontalAlignment = horizontal,
        VerticalAlignment = vertical ?? VerticalAlignment.Top,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>
    /// Ring stroke path. Its Width/Height are pinned to the ring diameter in
    /// <see cref="ApplyConfig"/> so the layout slot always equals the ring box: a path with
    /// no explicit size is sized to its geometry's bounds, so a partial arc would be centered
    /// with a shifted origin and drift away from the track as its bounds shrink.
    /// </summary>
    private static Path NewRingPath() => new()
    {
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static void SetRow(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Same-hue horizontal gradient over the bar fill's own bounds, matching the legacy bar look.</summary>
    private static LinearGradientBrush BuildGradient(Color color) => new(
        BuildGradientStops(color),
        new Point(0, 0),
        new Point(1, 0));

    /// <summary>
    /// Same-hue horizontal gradient mapped absolutely across the ring box, so the arc's hue
    /// stays stable while the fill grows instead of rescaling with the arc's bounds.
    /// </summary>
    private static LinearGradientBrush BuildRingGradient(Color color, double diameter) => new(
        BuildGradientStops(color),
        new Point(0, 0),
        new Point(diameter, 0))
    {
        MappingMode = BrushMappingMode.Absolute,
    };

    private static GradientStopCollection BuildGradientStops(Color color) => new()
    {
        new GradientStop(Color.FromArgb((byte)(FillStartAlpha * 255), color.R, color.G, color.B), 0),
        new GradientStop(color, 1),
    };

    /// <summary>
    /// Arc geometry from 12 o'clock filling clockwise by the ratio; null when nothing is
    /// filled. The stroke centerline sits on radius <c>(diameter - thickness) / 2</c> so
    /// the ring fits inside the diameter square.
    /// </summary>
    private static Geometry? BuildRingArc(double ratio, double diameter, double thickness)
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
