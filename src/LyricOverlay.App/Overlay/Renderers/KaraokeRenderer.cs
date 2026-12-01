using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// Single-line karaoke: the current line sweeps from the fill color to the remaining color
/// with the intra-line fraction. The gradient spans the measured text ink rather than the
/// box, so the fill edge sits on the glyphs for every alignment (fixes v2's centered sweep).
/// Line changes play the configured transition on the whole stack.
/// </summary>
public sealed class KaraokeRenderer : IElementRenderer
{
    private const double TransitionEase = 0.2;
    private const double SettleEpsilon = 0.002;
    private const double SlideDistance = 14;
    private const double DefaultWidth = 1400;
    private const double MinWidth = 200;

    private readonly StackPanel _stack = new();
    private readonly TranslateTransform _slide = new();
    private readonly StrokedTextBlock _line = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
    private readonly StrokedTextBlock _secondary = new()
    {
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 4, 0, 0),
        Visibility = Visibility.Collapsed,
    };
    private readonly LinearGradientBrush _sweep = new() { MappingMode = BrushMappingMode.Absolute };
    private readonly GradientStop[] _stops = new GradientStop[6];

    private KaraokeProps _props = new();
    private double _width = DefaultWidth;
    private double _inkWidth;
    private Color _fill = Colors.White;
    private Color _remaining = Colors.Gray;
    private double _brightness;
    private string? _shownText;
    private double _shownFraction = double.NaN;
    private double _shownBrightness = double.NaN;
    private LineTransition _transition = LineTransition.None;
    private double _transitionT = 1;

    public KaraokeRenderer()
    {
        for (var i = 0; i < _stops.Length; i++)
        {
            _stops[i] = new GradientStop();
            _sweep.GradientStops.Add(_stops[i]);
        }

        _line.Foreground = _sweep;
        _stack.RenderTransform = _slide;
        _stack.Children.Add(_line);
        _stack.Children.Add(_secondary);
    }

    public FrameworkElement View => _stack;

    public void Apply(Element element, RenderStyle style)
    {
        _props = element.Props as KaraokeProps ?? new KaraokeProps();
        _width = Math.Max(MinWidth, element.Frame.Width > 0 ? element.Frame.Width : DefaultWidth);
        _fill = style.Color(_props.FillColor);
        _remaining = style.Color(_props.RemainingColor);
        _line.Width = _width;
        _secondary.Width = _width;
        style.ApplyText(_line, _props, _props.FontSize, _sweep);
        style.ApplyText(_secondary, _props, _props.FontSize * SecondaryLines.FontScale, style.Brush(_props.SecondaryColor, _props.Color));
        _secondary.Opacity = SecondaryLines.Opacity;
        if (_props.Transition == LineTransition.None)
        {
            EndTransition();
        }

        _inkWidth = MeasureInk(_line.Text);
        _shownFraction = double.NaN;
        _shownBrightness = double.NaN;
    }

    public bool HasContent(FrameContext frame) => frame.Lyrics is { Lines.Count: > 0 };

    public void Tick(FrameContext frame)
    {
        var line = frame.Line() ?? (frame.Lyrics is { Lines.Count: > 0 } doc ? doc.Lines[0] : null);
        var text = line?.Text ?? "";
        if (!string.Equals(text, _shownText, StringComparison.Ordinal))
        {
            var first = _shownText is null;
            _shownText = text;
            _line.Text = text;
            _inkWidth = MeasureInk(text);
            var secondary = SecondaryLines.For(line, _props.Secondary);
            _secondary.Text = string.Join("\n", secondary);
            _secondary.Visibility = secondary.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _shownFraction = double.NaN;
            if (!first && !frame.Editing)
            {
                StartTransition();
            }
        }

        var fraction = frame.LineIndex < 0 ? 0 : frame.LineFraction;
        if (double.IsNaN(_shownFraction) || Math.Abs(fraction - _shownFraction) > 0.0005 || Math.Abs(_brightness - _shownBrightness) > 0.002)
        {
            _shownFraction = fraction;
            _shownBrightness = _brightness;
            UpdateSweep(fraction);
        }

        UpdateTransition();
    }

    public void ApplyDynamics(FrameContext frame, double intensity)
        => _brightness = intensity <= 0 ? 0 : Math.Min(0.6, intensity * (0.08 * frame.Breath + 0.12 * frame.Pulse));

    private void UpdateSweep(double fraction)
    {
        var gradient = KaraokeSweep.Build(_props.Sweep, fraction, _width, _inkWidth, _props.Align);
        var start = gradient.StartX;
        var end = Math.Max(gradient.EndX, start + 1);
        _sweep.StartPoint = new Point(start, 0);
        _sweep.EndPoint = new Point(end, 0);
        var fill = _brightness <= 0.001 ? _fill : RenderKit.Brighten(_fill, _brightness);
        var count = gradient.Stops.Count;
        for (var i = 0; i < _stops.Length; i++)
        {
            // Pad unused stops with the last one so the brush keeps a fixed stop count.
            var (offset, completed) = gradient.Stops[Math.Min(i, count - 1)];
            _stops[i].Offset = offset;
            _stops[i].Color = completed ? fill : _remaining;
        }
    }

    private double MeasureInk(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var probe = new TextBlock
        {
            Text = text,
            FontFamily = _line.FontFamily,
            FontSize = _line.FontSize,
            FontWeight = _line.FontWeight,
            FontStyle = _line.FontStyle,
        };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }

    private void StartTransition()
    {
        _transition = _props.Transition;
        _transitionT = _transition == LineTransition.None ? 1 : 0;
    }

    private void UpdateTransition()
    {
        if (_transition == LineTransition.None)
        {
            return;
        }

        _transitionT += (1 - _transitionT) * TransitionEase;
        if (_transitionT >= 1 - SettleEpsilon)
        {
            EndTransition();
            return;
        }

        var offset = SlideDistance * (1 - _transitionT);
        _stack.Opacity = _transitionT;
        _slide.X = _transition == LineTransition.SlideLeft ? offset : 0;
        _slide.Y = _transition == LineTransition.SlideUp ? offset : 0;
    }

    private void EndTransition()
    {
        _transition = LineTransition.None;
        _transitionT = 1;
        _stack.Opacity = 1;
        _slide.X = 0;
        _slide.Y = 0;
    }
}
