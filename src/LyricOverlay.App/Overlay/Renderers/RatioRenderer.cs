using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// Shared look of progress and volume: a bar or ring showing a 0..1 ratio, with text parts
/// placed around it (or plain text only). Subclasses supply the ratio and the part texts.
/// </summary>
public abstract class RatioRenderer : IElementRenderer
{
    private const double TrackAlpha = 0.18;
    private const byte FillStartAlpha = 115; // 0.45
    private const double DefaultLength = 240;
    private const double IconHitSlop = 4;
    private static readonly FontFamily IconFont = new("Segoe MDL2 Assets");

    private readonly Grid _root = new();
    private readonly Grid _barContent = new();
    private readonly Border _track = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _fill = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _ringContent = new();
    private readonly Path _ringTrack = RingPath();
    private readonly Path _ringFill = RingPath();
    private readonly StrokedTextBlock _top = NewText(HorizontalAlignment.Center);
    private readonly StrokedTextBlock _bottom = NewText(HorizontalAlignment.Center);
    private readonly StrokedTextBlock _left = NewText(HorizontalAlignment.Left, VerticalAlignment.Center);
    private readonly StrokedTextBlock _right = NewText(HorizontalAlignment.Right, VerticalAlignment.Center);
    private readonly StrokedTextBlock _leftGhost = NewGhost(HorizontalAlignment.Left);
    private readonly StrokedTextBlock _rightGhost = NewGhost(HorizontalAlignment.Right);
    private readonly StrokedTextBlock _center = NewText(HorizontalAlignment.Center, VerticalAlignment.Center);
    private readonly Grid _textOnly = new();
    private readonly StrokedTextBlock _plain = NewText(HorizontalAlignment.Center);

    private RatioProps _props = null!;
    private RenderStyle _style = null!;
    private ElementType _type;
    private double _length = DefaultLength;
    private double _thickness = 4;
    private double _shownRatio = double.NaN;
    private double _shownFillWidth = double.NaN;
    private double _lastRatio;
    private RatioRows _rows = RatioRows.Empty;
    private RatioRows _widestRows = RatioRows.Empty;
    private LinearGradientBrush? _fillBrush;
    private GradientStop? _sheenStop;
    private Color _barColor = Colors.White;
    private readonly ScaleTransform _iconScale = new(1, 1);
    private StrokedTextBlock? _iconBlock;

    protected RatioRenderer()
    {
        _track.Child = _fill;
        _track.SizeChanged += (_, _) => UpdateBarFill(force: true);
        _barContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _barContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _barContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var band = new Grid();
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // Hidden ghosts hold the widest text each side column can show, so the auto columns
        // (and with them the track) keep their width while the visible text changes.
        Grid.SetColumn(_leftGhost, 0);
        Grid.SetColumn(_left, 0);
        Grid.SetColumn(_track, 1);
        Grid.SetColumn(_right, 2);
        Grid.SetColumn(_rightGhost, 2);
        band.Children.Add(_leftGhost);
        band.Children.Add(_rightGhost);
        band.Children.Add(_left);
        band.Children.Add(_track);
        band.Children.Add(_right);
        Grid.SetRow(_top, 0);
        Grid.SetRow(band, 1);
        Grid.SetRow(_bottom, 2);
        _barContent.Children.Add(_top);
        _barContent.Children.Add(band);
        _barContent.Children.Add(_bottom);

        _ringContent.Children.Add(_ringTrack);
        _ringContent.Children.Add(_ringFill);
        _ringContent.Children.Add(_center);

        _textOnly.Children.Add(_plain);

        _root.Children.Add(_barContent);
        _root.Children.Add(_ringContent);
        _root.Children.Add(_textOnly);
    }

    public FrameworkElement View => _root;

    public virtual void Apply(Element element, RenderStyle style)
    {
        _props = element.Props as RatioProps ?? DefaultProps();
        _style = style;
        _type = element.Type;
        _length = element.Frame.Width > 0 ? element.Frame.Width : DefaultLength;
        _thickness = Math.Max(1, _props.Thickness);
        _barColor = style.Color(_props.BarColor);

        var textBrush = style.Brush(_props.Color);
        foreach (var block in new[] { _top, _bottom, _left, _right, _center, _plain, _leftGhost, _rightGhost })
        {
            style.ApplyText(block, _props, _props.FontSize, textBrush);
        }

        var s = Math.Max(0, _props.TextSpacing);
        _top.Margin = new Thickness(0, 0, 0, s);
        _bottom.Margin = new Thickness(0, s, 0, 0);
        _left.Margin = new Thickness(0, 0, s, 0);
        _right.Margin = new Thickness(s, 0, 0, 0);
        _leftGhost.Margin = _left.Margin;
        _rightGhost.Margin = _right.Margin;
        _plain.TextAlignment = RenderKit.Alignment(_props.Align);
        _plain.HorizontalAlignment = RenderKit.Horizontal(_props.Align);

        _barContent.Visibility = _props.Style == RatioStyle.Bar ? Visibility.Visible : Visibility.Collapsed;
        _ringContent.Visibility = _props.Style == RatioStyle.Ring ? Visibility.Visible : Visibility.Collapsed;
        _textOnly.Visibility = _props.Style == RatioStyle.None ? Visibility.Visible : Visibility.Collapsed;

        // Bar geometry. The band is the element's width; the track takes the star column left
        // over by the side texts, and the fill is measured against the track's actual width.
        _track.Height = _thickness;
        _track.CornerRadius = new CornerRadius(_thickness / 2);
        _fill.CornerRadius = _track.CornerRadius;
        _track.Background = RenderKit.Brush(Color.FromArgb((byte)Math.Round(255 * TrackAlpha), _barColor.R, _barColor.G, _barColor.B));
        _barContent.Width = _length;

        // Ring geometry.
        _ringContent.Width = _length;
        _ringContent.Height = _length;
        foreach (var path in new[] { _ringTrack, _ringFill })
        {
            path.Width = _length;
            path.Height = _length;
            path.StrokeThickness = _thickness;
        }

        _ringTrack.Stroke = _track.Background;
        _ringTrack.Data = BuildRingArc(1, _length, _thickness);
        _center.MaxWidth = Math.Max(0, _length - 2 * _thickness - 12);

        _fillBrush = BuildFillBrush(_barColor, _props.Style == RatioStyle.Ring, _length, out _sheenStop);
        _fill.Background = _fillBrush;
        _ringFill.Stroke = _fillBrush;
        _shownRatio = double.NaN;
        _shownFillWidth = double.NaN;
        _rows = RatioRows.Empty;
        _widestRows = RatioRows.Empty;
        SetGhost(_leftGhost, null);
        SetGhost(_rightGhost, null);
    }

    public virtual bool HasContent(FrameContext frame) => true;

    public void Tick(FrameContext frame)
    {
        var rows = RatioRows.Plan(_props, kind => PartText(kind, frame), RatioRows.SeparatorFor(_type));
        if (rows != _rows)
        {
            _rows = rows;
            if (_props.Style == RatioStyle.None)
            {
                SetRow(_plain, rows.Top);
            }
            else
            {
                SetRow(_top, rows.Top);
                SetRow(_bottom, rows.Bottom);
                SetRow(_left, rows.Left);
                SetRow(_right, rows.Right);
                SetRow(_center, rows.Center);
            }
        }

        if (_props.Style == RatioStyle.Bar)
        {
            // Side columns size to the widest text their parts can show, so the track keeps
            // its length as "9%" becomes "100%" or the clock gains a digit.
            var widest = RatioRows.Plan(_props, kind => RatioRows.DigitTemplate(WidestPartText(kind, frame)), RatioRows.SeparatorFor(_type));
            if (widest != _widestRows)
            {
                _widestRows = widest;
                SetGhost(_leftGhost, widest.Left);
                SetGhost(_rightGhost, widest.Right);
            }
        }

        var ratio = Math.Clamp(Ratio(frame), 0, 1);
        _lastRatio = ratio;
        if (_props.Style == RatioStyle.Bar)
        {
            UpdateBarFill(force: false);
        }
        else if (_props.Style == RatioStyle.Ring)
        {
            if (double.IsNaN(_shownRatio) || Math.Abs(ratio - _shownRatio) >= 0.001)
            {
                _shownRatio = ratio;
                _ringFill.Data = BuildRingArc(ratio, _length, _thickness);
            }
        }
    }

    public virtual void ApplyDynamics(FrameContext frame, double intensity)
    {
    }

    /// <summary>Moves the sheen highlight along the fill; strength ≤0.01 parks it.</summary>
    protected void SetSheen(double position, double strength)
    {
        if (_sheenStop is null)
        {
            return;
        }

        if (strength <= 0.01)
        {
            if (_sheenStop.Color.A != 0)
            {
                _sheenStop.Offset = 0;
                _sheenStop.Color = Color.FromArgb(0, _sheenStop.Color.R, _sheenStop.Color.G, _sheenStop.Color.B);
            }

            return;
        }

        _sheenStop.Offset = Math.Clamp(position, 0, 1);
        var a = (byte)Math.Round(255 * Math.Clamp(strength, 0, 1) * 0.8);
        _sheenStop.Color = Color.FromArgb(a, _sheenStop.Color.R, _sheenStop.Color.G, _sheenStop.Color.B);
    }

    /// <summary>Sizes the bar fill to the last ratio of the track's laid-out width (the element width until the first layout pass).</summary>
    private void UpdateBarFill(bool force)
    {
        if (_props?.Style != RatioStyle.Bar)
        {
            return;
        }

        var trackWidth = _track.ActualWidth > 0 ? _track.ActualWidth : _length;
        var width = Math.Round(_lastRatio * trackWidth, 2);
        if (force || double.IsNaN(_shownFillWidth) || Math.Abs(width - _shownFillWidth) >= 0.25)
        {
            _shownFillWidth = width;
            _fill.Width = width;
        }
    }

    protected abstract RatioProps DefaultProps();

    protected abstract double Ratio(FrameContext frame);

    protected abstract string? PartText(PartKind kind, FrameContext frame);

    /// <summary>
    /// The widest text <paramref name="kind"/> can show for the current content (digits are
    /// normalized afterwards); sizes the bar's side columns. Defaults to the current text.
    /// </summary>
    protected virtual string? WidestPartText(PartKind kind, FrameContext frame) => PartText(kind, frame);

    private void SetRow(StrokedTextBlock block, string? text)
    {
        if (text is null)
        {
            block.Visibility = Visibility.Collapsed;
            TrackIcon(block, false);
            return;
        }

        block.Visibility = Visibility.Visible;
        TrackIcon(block, WriteText(block, text));
    }

    /// <summary>Fills a layout-only ghost: hidden but still measured, or collapsed when null. Never carries the icon scale.</summary>
    private void SetGhost(StrokedTextBlock block, string? text)
    {
        if (text is null)
        {
            block.Visibility = Visibility.Collapsed;
            return;
        }

        block.Visibility = Visibility.Hidden;
        WriteText(block, text);
    }

    /// <summary>Writes <paramref name="text"/> into <paramref name="block"/>; returns whether it leads with an icon glyph.</summary>
    private bool WriteText(StrokedTextBlock block, string text)
    {
        var glyphEnd = IconPrefixLength(text);
        if (glyphEnd == 0)
        {
            block.Text = text;
            block.ApplyOutline(_style.OutlineEnabled, _style.OutlineBrush, _style.General.OutlineThickness);
            return false;
        }

        // Volume icon glyphs live in the private-use area of Segoe MDL2 Assets.
        block.ApplyOutline(false, null, 0);
        block.Inlines.Clear();
        block.Inlines.Add(new Run(text[..glyphEnd]) { FontFamily = IconFont });
        if (glyphEnd < text.Length)
        {
            block.Inlines.Add(new Run(text[glyphEnd..]));
        }

        return true;
    }

    /// <summary>Whether <paramref name="point"/> (in <see cref="View"/> coordinates) is on the icon text block, with a small slop.</summary>
    protected bool IconContains(Point point)
    {
        if (_iconBlock is not { IsVisible: true } icon)
        {
            return false;
        }

        var rect = new Rect(icon.TranslatePoint(new Point(0, 0), _root), new Size(icon.ActualWidth, icon.ActualHeight));
        rect.Inflate(IconHitSlop, IconHitSlop);
        return rect.Contains(point);
    }

    /// <summary>Scales the icon block around its center (hover/press feedback).</summary>
    protected void SetIconScale(double scale)
    {
        if (Math.Abs(_iconScale.ScaleX - scale) > 0.001)
        {
            _iconScale.ScaleX = _iconScale.ScaleY = scale;
        }
    }

    /// <summary>Remembers which text block leads with the icon glyph; only that block carries the icon scale.</summary>
    private void TrackIcon(StrokedTextBlock block, bool isIcon)
    {
        if (isIcon)
        {
            if (!ReferenceEquals(_iconBlock, block))
            {
                if (_iconBlock is not null)
                {
                    _iconBlock.RenderTransform = Transform.Identity;
                }

                _iconBlock = block;
                block.RenderTransformOrigin = new Point(0.5, 0.5);
                block.RenderTransform = _iconScale;
            }
        }
        else if (ReferenceEquals(_iconBlock, block))
        {
            block.RenderTransform = Transform.Identity;
            _iconBlock = null;
        }
    }

    private static StrokedTextBlock NewGhost(HorizontalAlignment horizontal)
    {
        var block = NewText(horizontal, VerticalAlignment.Center);
        block.Visibility = Visibility.Collapsed;
        block.IsHitTestVisible = false;
        return block;
    }

    private static int IconPrefixLength(string text)
    {
        var i = 0;
        while (i < text.Length && text[i] >= (char)0xE000 && text[i] <= (char)0xF8FF)
        {
            i++;
        }

        return i;
    }

    private static StrokedTextBlock NewText(HorizontalAlignment horizontal, VerticalAlignment vertical = VerticalAlignment.Top) => new()
    {
        HorizontalAlignment = horizontal,
        VerticalAlignment = vertical,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Visibility = Visibility.Collapsed,
    };

    private static Path RingPath() => new()
    {
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static LinearGradientBrush BuildFillBrush(Color color, bool ring, double diameter, out GradientStop sheen)
    {
        var highlight = RenderKit.Lerp(color, Colors.White, 0.55);
        sheen = new GradientStop(Color.FromArgb(0, highlight.R, highlight.G, highlight.B), 0);
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = ring ? new Point(diameter, 0) : new Point(1, 0),
            MappingMode = ring ? BrushMappingMode.Absolute : BrushMappingMode.RelativeToBoundingBox,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(FillStartAlpha, color.R, color.G, color.B), 0));
        brush.GradientStops.Add(sheen);
        brush.GradientStops.Add(new GradientStop(color, 1));
        return brush;
    }

    /// <summary>Clockwise arc from 12 o'clock covering <paramref name="ratio"/> of the circle.</summary>
    internal static Geometry? BuildRingArc(double ratio, double diameter, double thickness)
    {
        if (ratio <= 0)
        {
            return null;
        }

        var r = Math.Max(1, (diameter - thickness) / 2);
        var cx = diameter / 2;
        var cy = diameter / 2;
        var start = new Point(cx, cy - r);
        var figure = new PathFigure { StartPoint = start, IsClosed = false, IsFilled = false };
        var size = new Size(r, r);
        if (ratio >= 1)
        {
            figure.Segments.Add(new ArcSegment(new Point(cx, cy + r), size, 0, false, System.Windows.Media.SweepDirection.Clockwise, true));
            figure.Segments.Add(new ArcSegment(start, size, 0, false, System.Windows.Media.SweepDirection.Clockwise, true));
        }
        else
        {
            var angle = ratio * 2 * Math.PI;
            var end = new Point(cx + r * Math.Sin(angle), cy - r * Math.Cos(angle));
            figure.Segments.Add(new ArcSegment(end, size, 0, ratio > 0.5, System.Windows.Media.SweepDirection.Clockwise, true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }
}
