using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>时钟元素: local time with an optional date line; text is reformatted only when the second changes.</summary>
public sealed class ClockRenderer : IElementRenderer
{
    private readonly StackPanel _stack = new();
    private readonly StrokedTextBlock _time = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StrokedTextBlock _date = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _root;
    private ClockProps _props = new();
    private long _lastSecond = long.MinValue;

    public ClockRenderer()
    {
        _stack.Children.Add(_time);
        _stack.Children.Add(_date);
        _root = new Border { Background = System.Windows.Media.Brushes.Transparent, Child = _stack };
    }

    public FrameworkElement View => _root;

    public void Apply(Element element, RenderStyle style)
    {
        _props = element.Props as ClockProps ?? new ClockProps();
        style.ApplyText(_time, _props, _props.FontSize, style.Brush(_props.Color));
        style.ApplyText(_date, _props, _props.FontSize * Math.Clamp(_props.DateScale, 0.2, 2), style.Brush(_props.DateColor, _props.Color));
        _stack.Width = element.Frame.Width > 0 ? element.Frame.Width : double.NaN;
        _date.Visibility = _props.ShowDate ? Visibility.Visible : Visibility.Collapsed;

        // Format/date settings may have changed: force a refresh on the next tick.
        _lastSecond = long.MinValue;
    }

    public bool HasContent(FrameContext frame) => true;

    public void Tick(FrameContext frame)
    {
        var now = frame.LocalTime;
        var second = now.Ticks / TimeSpan.TicksPerSecond;
        if (second == _lastSecond)
        {
            return;
        }

        _lastSecond = second;
        var text = ClockFormatter.Format(now, _props.Format, _props.CustomFormat, _props.ShowDate, _props.DateFormat);
        if (_time.Text != text.Time)
        {
            _time.Text = text.Time;
        }

        var date = text.Date ?? "";
        if (_date.Text != date)
        {
            _date.Text = date;
        }
    }
}
