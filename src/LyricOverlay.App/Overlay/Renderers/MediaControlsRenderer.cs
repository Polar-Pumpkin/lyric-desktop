using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Media;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// 媒体控制元素: a row/column of 媒体按钮 (ADR 0005). An 交互元素: each button is hit-tested on its own
/// cell; unavailable buttons are dimmed and not clickable. Clicks are dispatched by the overlay controller.
/// </summary>
public sealed class MediaControlsRenderer : IInteractiveRenderer
{
    private const double DimmedOpacity = 0.35;
    private const double HoverScale = 1.15;
    private const double PressedScale = 0.9;
    private const double GlyphRatio = 0.55;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly IMediaSession? _session;
    private readonly Canvas _canvas = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _root;
    private readonly List<Cell> _cells = new();
    private IReadOnlyList<MediaButtonRect> _rects = Array.Empty<MediaButtonRect>();
    private Brush _color = Brushes.White;
    private Brush _hoverColor = Brushes.White;
    private MediaSessionState? _lastState;
    private bool? _lastMuted;
    private bool _dirty = true;
    private int _hitIndex = -1;
    private int _shownActive = -1;
    private bool _shownPressed;

    public MediaControlsRenderer(IMediaSession? session)
    {
        _session = session;
        _root = new Border { Background = Brushes.Transparent, Child = _canvas };
    }

    public FrameworkElement View => _root;

    public void Apply(Element element, RenderStyle style)
    {
        var props = element.Props as MediaControlsProps ?? new MediaControlsProps();
        _color = style.Brush(props.Color);
        _hoverColor = style.Brush(props.HoverColor, props.Color);

        var buttons = props.Buttons ?? new List<MediaButtonKind>();
        var size = Math.Max(0, props.ButtonSize);
        _rects = MediaButtonLayout.Arrange(buttons.Count, props.Orientation, size, props.Spacing);
        var (width, height) = MediaButtonLayout.Extent(buttons.Count, props.Orientation, size, props.Spacing);
        _canvas.Width = width;
        _canvas.Height = height;
        _canvas.HorizontalAlignment = props.HorizontalAlign switch
        {
            HorizontalAlign.Left => HorizontalAlignment.Left,
            HorizontalAlign.Right => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center,
        };
        _canvas.VerticalAlignment = props.VerticalAlign switch
        {
            VerticalAlign.Top => VerticalAlignment.Top,
            VerticalAlign.Bottom => VerticalAlignment.Bottom,
            _ => VerticalAlignment.Center,
        };

        _canvas.Children.Clear();
        _cells.Clear();
        for (var i = 0; i < buttons.Count; i++)
        {
            var cell = new Cell(buttons[i], size, _color);
            Canvas.SetLeft(cell.View, _rects[i].Left);
            Canvas.SetTop(cell.View, _rects[i].Top);
            _canvas.Children.Add(cell.View);
            _cells.Add(cell);
        }

        _hitIndex = -1;
        _shownActive = -1;
        _shownPressed = false;
        _dirty = true;
    }

    public bool HasContent(FrameContext frame) => _cells.Count > 0;

    public void Tick(FrameContext frame)
    {
        var state = _session?.State ?? MediaSessionState.None;
        var muted = frame.Volume?.IsMuted;
        if (!_dirty && state == _lastState && muted == _lastMuted)
        {
            return;
        }

        _dirty = false;
        _lastState = state;
        _lastMuted = muted;
        foreach (var cell in _cells)
        {
            cell.Update(MediaButtons.IsAvailable(cell.Kind, state, muted), MediaButtons.Glyph(cell.Kind, state.IsPlaying, muted ?? false));
        }
    }

    public bool HitAction(Point pointInView)
    {
        var p = ToCanvas(pointInView);
        _hitIndex = MediaButtonLayout.Hit(_rects, p.X, p.Y);
        return _hitIndex >= 0 && _hitIndex < _cells.Count && _cells[_hitIndex].Available;
    }

    /// <summary>The available 媒体按钮 under <paramref name="pointInView"/>, or null.</summary>
    public MediaButtonKind? ActionAt(Point pointInView)
    {
        var p = ToCanvas(pointInView);
        var index = MediaButtonLayout.Hit(_rects, p.X, p.Y);
        return index >= 0 && index < _cells.Count && _cells[index].Available ? _cells[index].Kind : null;
    }

    /// <summary>Button rects are in canvas space; the canvas is aligned inside the view, so shift the point.</summary>
    private Point ToCanvas(Point pointInView) => _root.TranslatePoint(pointInView, _canvas);

    public void SetPointer(bool hovered, bool overAction, bool pressed)
    {
        var active = overAction ? _hitIndex : -1;
        if (active == _shownActive && pressed == _shownPressed)
        {
            return;
        }

        if (_shownActive >= 0 && _shownActive < _cells.Count)
        {
            _cells[_shownActive].SetPointer(_color, 1);
        }

        if (active >= 0 && active < _cells.Count)
        {
            _cells[active].SetPointer(_hoverColor, pressed ? PressedScale : HoverScale);
        }

        _shownActive = active;
        _shownPressed = pressed;
    }

    private sealed class Cell
    {
        private readonly TextBlock _text;
        private readonly ScaleTransform _scale = new(1, 1);

        public Cell(MediaButtonKind kind, double size, Brush color)
        {
            Kind = kind;
            _text = new TextBlock
            {
                FontFamily = IconFont,
                FontSize = Math.Max(1, size * GlyphRatio),
                Foreground = color,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
            };
            View = new Border
            {
                Width = size,
                Height = size,
                Background = Brushes.Transparent,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _scale,
                Child = _text,
            };
        }

        public MediaButtonKind Kind { get; }

        public Border View { get; }

        public bool Available { get; private set; }

        public void Update(bool available, string glyph)
        {
            Available = available;
            if (_text.Text != glyph)
            {
                _text.Text = glyph;
            }

            View.Opacity = available ? 1 : DimmedOpacity;
        }

        public void SetPointer(Brush color, double scale)
        {
            _text.Foreground = color;
            _scale.ScaleX = scale;
            _scale.ScaleY = scale;
        }
    }
}
