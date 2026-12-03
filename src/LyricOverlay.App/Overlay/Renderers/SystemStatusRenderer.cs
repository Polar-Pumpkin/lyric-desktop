using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.SystemStatus;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// 系统状态元素: an ordered row/column of 系统指标 entries (label + value), built-in metrics first, then the
/// HWiNFO 指标 entries. Values are reformatted only when the monitor publishes a new snapshot; a value cell
/// never shrinks until the next Apply, so the row does not jitter as digits change.
/// </summary>
public sealed class SystemStatusRenderer : IElementRenderer
{
    private readonly StackPanel _stack = new();
    private readonly Border _root;
    private readonly List<Entry> _entries = new();
    private SystemStatusProps _props = new();
    private SystemMetrics? _shown;
    private bool _dirty = true;

    public SystemStatusRenderer()
    {
        _root = new Border { Background = System.Windows.Media.Brushes.Transparent, Child = _stack };
    }

    public FrameworkElement View => _root;

    public void Apply(Element element, RenderStyle style)
    {
        _props = element.Props as SystemStatusProps ?? new SystemStatusProps();
        _stack.Children.Clear();
        _entries.Clear();

        var horizontal = _props.Orientation != MediaOrientation.Vertical;
        _stack.Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
        var align = RenderKit.Horizontal(_props.Align);
        _stack.HorizontalAlignment = align;
        var valueBrush = style.Brush(_props.Color);
        var labelBrush = style.Brush(_props.LabelColor, _props.Color);
        var spacing = Math.Max(0, _props.Spacing);
        var gap = _props.FontSize * 0.35;

        void Add(string labelText, Func<SystemMetrics, string> format)
        {
            var label = new StrokedTextBlock { Text = labelText, Margin = new Thickness(0, 0, gap, 0) };
            style.ApplyText(label, _props, _props.FontSize, labelBrush);
            label.Visibility = _props.ShowLabels ? Visibility.Visible : Visibility.Collapsed;

            var value = new StrokedTextBlock { Text = MetricFormatter.Missing };
            style.ApplyText(value, _props, _props.FontSize, valueBrush);

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = align,
                Margin = _entries.Count == 0 ? default : horizontal ? new Thickness(spacing, 0, 0, 0) : new Thickness(0, spacing, 0, 0),
            };
            row.Children.Add(label);
            row.Children.Add(value);
            _stack.Children.Add(row);
            _entries.Add(new Entry(format, value));
        }

        foreach (var kind in _props.Metrics ?? new List<MetricKind>())
        {
            Add(_props.LabelFor(kind), snapshot => MetricFormatter.Format(kind, snapshot));
        }

        foreach (var metric in _props.HwinfoMetrics ?? new List<HwinfoMetric>())
        {
            if (string.IsNullOrWhiteSpace(metric.Match))
            {
                continue;
            }

            var match = metric.Match;
            Add(metric.DisplayLabel(), snapshot => MetricFormatter.Hwinfo(HwinfoParser.Find(snapshot.Hwinfo, match)));
        }

        _root.Width = element.Frame.Width > 0 ? element.Frame.Width : double.NaN;
        _dirty = true;
    }

    public bool HasContent(FrameContext frame) => _entries.Count > 0;

    public void Tick(FrameContext frame)
    {
        var metrics = frame.Metrics;
        if (!_dirty && ReferenceEquals(metrics, _shown))
        {
            return;
        }

        _dirty = false;
        _shown = metrics;
        var snapshot = metrics ?? SystemMetrics.Empty;
        foreach (var entry in _entries)
        {
            var text = entry.Format(snapshot);
            if (entry.Value.Text == text)
            {
                continue;
            }

            // Keep the widest width seen so far: neighbours don't shift as values change length.
            entry.Value.MinWidth = Math.Max(entry.Value.MinWidth, entry.Value.ActualWidth);
            entry.Value.Text = text;
        }
    }

    private sealed record Entry(Func<SystemMetrics, string> Format, StrokedTextBlock Value);
}
