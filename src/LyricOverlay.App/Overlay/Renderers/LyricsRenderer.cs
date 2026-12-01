using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// Scrolling multi-line lyrics: a window of lines around the current one, the current line
/// eased toward a larger scale, full opacity and the highlight color; the stack scrolls
/// smoothly with the intra-line progress.
/// </summary>
public sealed class LyricsRenderer : IElementRenderer
{
    private const int SlotsBeforeAndAfter = 8;
    private const double EaseStep = 0.25;
    private const double SettleEpsilon = 0.001;
    private const double ScrollEpsilon = 0.25;
    private const double DefaultWidth = 1200;
    private const double DefaultHeight = 420;
    private const double SecondaryGap = 4;

    private readonly Border _viewport;
    private readonly Canvas _stack = new();
    private readonly TranslateTransform _scroll = new();
    private readonly Slot[] _slots;

    private LyricsProps _props = new();
    private RenderStyle _style = null!;
    private Color _color = Colors.White;
    private Color _highlight = Colors.White;
    private Brush _secondaryBrush = Brushes.White;
    private IReadOnlyList<LyricLine>? _lines;
    private int _current = -1;
    private int _windowStart;
    private double _totalHeight;
    private bool _dirty = true;

    public LyricsRenderer()
    {
        _slots = new Slot[SlotsBeforeAndAfter * 2 + 1];
        _stack.RenderTransform = _scroll;
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new Slot();
            _stack.Children.Add(_slots[i].Panel);
        }

        _viewport = new Border { Background = Brushes.Transparent, ClipToBounds = true, Child = _stack };
    }

    public FrameworkElement View => _viewport;

    public void Apply(Element element, RenderStyle style)
    {
        _props = element.Props as LyricsProps ?? new LyricsProps();
        _style = style;
        _viewport.Width = element.Frame.Width > 0 ? element.Frame.Width : DefaultWidth;
        _viewport.Height = element.Frame.Height > 0 ? element.Frame.Height : DefaultHeight;
        _color = style.Color(_props.Color);
        _highlight = style.Color(_props.HighlightColor, _props.Color);
        _secondaryBrush = style.Brush(_props.SecondaryColor, _props.Color);
        foreach (var slot in _slots)
        {
            slot.Panel.Width = _viewport.Width;
            style.ApplyText(slot.Main, _props, _props.FontSize, RenderKit.Brush(_color));
            style.ApplyText(slot.Secondary, _props, _props.FontSize * SecondaryLines.FontScale, _secondaryBrush);
            slot.Shown = double.NaN;
        }

        _dirty = true;
    }

    public bool HasContent(FrameContext frame) => frame.Lyrics is { Lines.Count: > 0 };

    public void Tick(FrameContext frame)
    {
        var lines = frame.Lyrics?.Lines;
        if (lines is null || lines.Count == 0)
        {
            _lines = null;
            return;
        }

        var index = Math.Max(0, frame.LineIndex);
        var fraction = frame.LineIndex < 0 ? 0 : frame.LineFraction;
        if (!ReferenceEquals(lines, _lines))
        {
            _lines = lines;
            _current = -1;
            _dirty = true;
        }

        if (index != _current || _dirty)
        {
            var snap = !ReferenceEquals(_lines, lines) || _current < 0;
            _current = index;
            _windowStart = Math.Max(0, index - SlotsBeforeAndAfter);
            Fill(lines, snap);
            Relayout();
            _dirty = false;
        }

        foreach (var slot in _slots)
        {
            if (slot.LineIndex >= 0)
            {
                slot.Ease(frame.Editing ? 1 : EaseStep);
                Render(slot);
            }
        }

        var si = index - _windowStart;
        var center = _slots[si].Top + _slots[si].Height / 2;
        if (si + 1 < _slots.Length && _slots[si + 1].LineIndex >= 0)
        {
            var next = _slots[si + 1].Top + _slots[si + 1].Height / 2;
            center += (next - center) * fraction;
        }

        var h = _viewport.Height;
        var offset = _totalHeight <= h ? -(h - _totalHeight) / 2 : Math.Clamp(center - h / 2, 0, _totalHeight - h);
        if (Math.Abs(_scroll.Y + offset) >= ScrollEpsilon)
        {
            _scroll.Y = -offset;
        }
    }

    private void Fill(IReadOnlyList<LyricLine> lines, bool snap)
    {
        var windowEnd = Math.Min(lines.Count - 1, _current + SlotsBeforeAndAfter);
        for (var i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            var lineIndex = _windowStart + i;
            if (lineIndex > windowEnd)
            {
                slot.LineIndex = -1;
                slot.Panel.Visibility = Visibility.Collapsed;
                continue;
            }

            var line = lines[lineIndex];
            var target = lineIndex == _current ? 1.0 : 0.0;
            if (slot.LineIndex != lineIndex || snap)
            {
                slot.Eased = target;
                slot.Shown = double.NaN;
            }

            slot.LineIndex = lineIndex;
            slot.Target = target;
            slot.Panel.Visibility = Visibility.Visible;
            slot.Main.Text = line.Text;
            var secondary = SecondaryLines.For(line, _props.Secondary);
            slot.Secondary.Text = string.Join("\n", secondary);
            slot.Secondary.Visibility = secondary.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Reserves each slot's height at the current-line scale so easing never reflows the
    /// stack; runs only when the window shifts or the style changes.
    /// </summary>
    private void Relayout()
    {
        var extraScale = Math.Max(0, _props.CurrentLineScale - 1);
        double cursor = 0;
        foreach (var slot in _slots)
        {
            if (slot.LineIndex < 0)
            {
                continue;
            }

            slot.Panel.Measure(new Size(_viewport.Width, double.PositiveInfinity));
            var mainHeight = slot.Main.DesiredSize.Height;
            var pad = mainHeight * extraScale / 2;
            slot.Main.Margin = new Thickness(0, pad, 0, pad);
            slot.Panel.Measure(new Size(_viewport.Width, double.PositiveInfinity));
            slot.Top = cursor;
            slot.Height = slot.Panel.DesiredSize.Height;
            Canvas.SetTop(slot.Panel, cursor);
            cursor += slot.Height + Math.Max(0, _props.LineSpacing);
        }

        _totalHeight = Math.Max(0, cursor - Math.Max(0, _props.LineSpacing));
    }

    private void Render(Slot slot)
    {
        var t = slot.Eased;
        if (!double.IsNaN(slot.Shown) && Math.Abs(t - slot.Shown) < SettleEpsilon)
        {
            return;
        }

        slot.Shown = t;
        var scale = 1 + (_props.CurrentLineScale - 1) * t;
        slot.Scale.ScaleX = scale;
        slot.Scale.ScaleY = scale;
        slot.Main.RenderTransformOrigin = new Point(_props.Align switch
        {
            TextAlign.Left => 0,
            TextAlign.Right => 1,
            _ => 0.5,
        }, 0.5);
        var inactive = Math.Clamp(_props.InactiveOpacity, 0, 1);
        slot.Main.Opacity = inactive + (1 - inactive) * t;
        slot.Main.Foreground = t <= SettleEpsilon ? RenderKit.Brush(_color) : RenderKit.Brush(RenderKit.Lerp(_color, _highlight, t));
        slot.Secondary.Opacity = SecondaryLines.Opacity * (0.35 + 0.65 * t);
    }

    private sealed class Slot
    {
        public Slot()
        {
            Main = new StrokedTextBlock { TextWrapping = TextWrapping.Wrap, RenderTransform = Scale };
            Secondary = new StrokedTextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, SecondaryGap, 0, 0) };
            Panel.Children.Add(Main);
            Panel.Children.Add(Secondary);
        }

        public StackPanel Panel { get; } = new();
        public StrokedTextBlock Main { get; }
        public StrokedTextBlock Secondary { get; }
        public ScaleTransform Scale { get; } = new();
        public int LineIndex { get; set; } = -1;
        public double Target { get; set; }
        public double Eased { get; set; }
        public double Shown { get; set; } = double.NaN;
        public double Top { get; set; }
        public double Height { get; set; }

        public void Ease(double step)
        {
            Eased += (Target - Eased) * step;
            if (Math.Abs(Target - Eased) < SettleEpsilon)
            {
                Eased = Target;
            }
        }
    }
}
