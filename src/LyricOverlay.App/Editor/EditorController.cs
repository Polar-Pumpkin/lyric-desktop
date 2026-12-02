using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using LyricOverlay.App.Overlay;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Layout;
using ConfigFrame = LyricOverlay.Core.Config.Frame;

namespace LyricOverlay.App.Editor;

/// <summary>
/// Turns pointer and keyboard input on the overlay window into <see cref="EditorDocument"/> operations
/// and paints the editor chrome (grid, selection frames, grips, guides, marquee, size label, banner)
/// on <see cref="OverlayWindow.Adorners"/>. All geometry decisions live in the Core editor types.
/// </summary>
internal sealed class EditorController : IDisposable
{
    private enum Mode
    {
        None,
        Move,
        Resize,
        Marquee,
    }

    private const double GridStep = 80;
    private const double MoveThreshold = 2;
    private const double GripSize = 9;
    private const string BannerText = "编辑模式　拖动移动 · 拖拽控制点缩放 · 方向键微调 · Esc 取消选择";

    private static readonly Color Accent = Color.FromRgb(0x4C, 0xC2, 0xFF);
    private static readonly Color GuideColor = Color.FromRgb(0xFF, 0x5C, 0xA8);

    private readonly OverlayWindow _window;
    private readonly EditorDocument _document;
    private readonly Action _applyLayout;
    private readonly DispatcherTimer _refreshTimer;
    private readonly Brush? _savedBackground;
    private readonly Cursor? _savedCursor;

    private Mode _mode;
    private Point _origin;
    private bool _additive;
    private bool _moved;
    private IReadOnlyList<string> _marqueeBase = Array.Empty<string>();
    private Dictionary<string, ConfigFrame> _startFrames = new();
    private LayoutRect _startUnion;
    private string? _resizeId;
    private ResizeHandle _handle;
    private LayoutRect _resizeStart;
    private string? _collapseTo;
    private double? _guideX;
    private double? _guideY;
    private LayoutRect? _marquee;
    private int _signature;
    private int _redraws;
    private bool _disposed;

    public EditorController(OverlayWindow window, EditorDocument document, Action applyLayout)
    {
        _window = window;
        _document = document;
        _applyLayout = applyLayout;

        var layer = window.Adorners;
        _savedBackground = layer.Background;
        _savedCursor = layer.Cursor;
        layer.Background = GridBrush();
        layer.Focusable = true;
        layer.MouseLeftButtonDown += OnMouseDown;
        layer.MouseMove += OnMouseMove;
        layer.MouseLeftButtonUp += OnMouseUp;
        layer.LostMouseCapture += OnLostCapture;
        window.PreviewKeyDown += OnKeyDown;
        document.SelectionChanged += Redraw;
        document.ContentChanged += OnContentChanged;

        _refreshTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(80) };
        _refreshTimer.Tick += (_, _) => Refresh();
        _refreshTimer.Start();

        Redraw();
    }

    public EditorDocument Document => _document;

    /// <summary>Raised when the user presses Esc with nothing selected.</summary>
    public event Action? ExitRequested;

    internal bool IsDragging => _mode != Mode.None;

    // ───────────────────────────── pointer ─────────────────────────────

    internal void PointerDown(Point p, ModifierKeys mods)
    {
        EndDrag();
        _origin = p;
        _moved = false;
        _collapseTo = null;
        _additive = (mods & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;

        if (_document.Selection.Count == 1 && TryBeginResize(p))
        {
            return;
        }

        var hit = EditorHitTest.ElementAt(Targets(), p.X, p.Y);
        if (hit is null)
        {
            _mode = Mode.Marquee;
            _marqueeBase = _additive ? _document.Selection.ToArray() : Array.Empty<string>();
            return;
        }

        if (_additive)
        {
            _document.Toggle(hit);
            if (!_document.IsSelected(hit))
            {
                return;
            }
        }
        else if (!_document.IsSelected(hit))
        {
            _document.SelectOnly(hit);
        }
        else if (_document.Selection.Count > 1)
        {
            _collapseTo = hit;
        }

        BeginMove();
    }

    internal void PointerMove(Point p, ModifierKeys mods)
    {
        switch (_mode)
        {
            case Mode.Move:
                DragMove(p, mods);
                break;
            case Mode.Resize:
                DragResize(p);
                break;
            case Mode.Marquee:
                DragMarquee(p);
                break;
            default:
                UpdateCursor(p);
                break;
        }
    }

    internal void PointerUp(Point p)
    {
        if (_mode == Mode.Marquee && !_moved && !_additive)
        {
            _document.ClearSelection();
        }
        else if (_mode == Mode.Move && !_moved && _collapseTo is { } id)
        {
            _document.SelectOnly(id);
        }

        EndDrag();
    }

    private bool TryBeginResize(Point p)
    {
        var id = _document.Selection[0];
        var element = _document.Find(id);
        if (element is null || BoundsOf(id) is not { } box)
        {
            return false;
        }

        var handle = EditorHitTest.HandleAt(box, p.X, p.Y, EditorHitTest.HandleGrabRadius, h => ResizePolicy.Allows(element.Type, h));
        if (handle == ResizeHandle.None)
        {
            return false;
        }

        _mode = Mode.Resize;
        _resizeId = id;
        _handle = handle;
        _resizeStart = box;
        return true;
    }

    private void BeginMove()
    {
        _startFrames = _document.SelectedElements.ToDictionary(e => e.Id, e => e.Frame.Clone());
        _startUnion = EditorHitTest.Union(_startFrames.Keys.Select(BoundsOf).OfType<LayoutRect>());
        _mode = Mode.Move;
    }

    private void DragMove(Point p, ModifierKeys mods)
    {
        var (cw, ch) = CanvasSize();
        if (cw <= 0 || ch <= 0)
        {
            return;
        }

        var dx = p.X - _origin.X;
        var dy = p.Y - _origin.Y;
        if (!_moved)
        {
            if (Math.Abs(dx) < MoveThreshold && Math.Abs(dy) < MoveThreshold)
            {
                return;
            }

            _moved = true;
            _collapseTo = null;
            _document.Checkpoint();
        }

        _guideX = null;
        _guideY = null;
        if ((mods & ModifierKeys.Alt) == 0)
        {
            var moving = new LayoutRect(_startUnion.Left + dx, _startUnion.Top + dy, _startUnion.Width, _startUnion.Height);
            var others = Targets().Where(t => !_startFrames.ContainsKey(t.Id)).Select(t => t.Bounds);
            var snap = Snapping.SnapRect(moving, cw, ch, others);
            dx += snap.DeltaX;
            dy += snap.DeltaY;
            _guideX = snap.GuideX;
            _guideY = snap.GuideY;
        }

        Run(() => _document.MoveFrom(_startFrames, dx, dy, cw, ch));
    }

    private void DragResize(Point p)
    {
        var (cw, ch) = CanvasSize();
        var element = _resizeId is null ? null : _document.Find(_resizeId);
        if (element is null || cw <= 0 || ch <= 0)
        {
            return;
        }

        var dx = p.X - _origin.X;
        var dy = p.Y - _origin.Y;
        if (!_moved)
        {
            if (Math.Abs(dx) < MoveThreshold && Math.Abs(dy) < MoveThreshold)
            {
                return;
            }

            _moved = true;
            _document.Checkpoint();
        }

        var scale = _window.Scale;
        var min = ResizePolicy.MinDesignSize * scale;
        var rect = ResizeMath.Resize(_resizeStart, _handle, dx, dy, min, min, ResizePolicy.KeepsAspect(element.Type));
        Run(() => _document.ResizeTo(element.Id, rect, scale, cw, ch));
    }

    private void DragMarquee(Point p)
    {
        var dx = p.X - _origin.X;
        var dy = p.Y - _origin.Y;
        if (!_moved)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < EditorHitTest.MarqueeThreshold)
            {
                return;
            }

            _moved = true;
        }

        var rect = EditorHitTest.Span(_origin.X, _origin.Y, p.X, p.Y);
        _marquee = rect;
        var ids = EditorHitTest.InMarquee(Targets(), rect);
        _document.SetSelection(_additive ? _marqueeBase.Union(ids).ToArray() : ids);
        Redraw();
    }

    private void EndDrag()
    {
        _mode = Mode.None;
        _guideX = null;
        _guideY = null;
        _marquee = null;
        _resizeId = null;
        _collapseTo = null;
        _startFrames = new Dictionary<string, ConfigFrame>();
        Redraw();
    }

    private void UpdateCursor(Point p)
    {
        Cursor cursor = Cursors.Arrow;
        if (_document.Selection.Count == 1
            && _document.Find(_document.Selection[0]) is { } element
            && BoundsOf(element.Id) is { } box)
        {
            var handle = EditorHitTest.HandleAt(box, p.X, p.Y, EditorHitTest.HandleGrabRadius, h => ResizePolicy.Allows(element.Type, h));
            if (handle != ResizeHandle.None)
            {
                cursor = CursorFor(handle);
            }
        }

        if (ReferenceEquals(cursor, Cursors.Arrow) && EditorHitTest.ElementAt(Targets(), p.X, p.Y) is { } hit)
        {
            cursor = _document.IsSelected(hit) ? Cursors.SizeAll : Cursors.Hand;
        }

        _window.Adorners.Cursor = cursor;
    }

    private static Cursor CursorFor(ResizeHandle handle) => handle switch
    {
        ResizeHandle.Left or ResizeHandle.Right => Cursors.SizeWE,
        ResizeHandle.Top or ResizeHandle.Bottom => Cursors.SizeNS,
        ResizeHandle.TopLeft or ResizeHandle.BottomRight => Cursors.SizeNWSE,
        _ => Cursors.SizeNESW,
    };

    // ───────────────────────────── keyboard ─────────────────────────────

    /// <summary>Handles an editor shortcut; returns true when the key was consumed.</summary>
    internal bool HandleKey(Key key, ModifierKeys mods)
    {
        var ctrl = (mods & ModifierKeys.Control) != 0;
        var shift = (mods & ModifierKeys.Shift) != 0;
        var (cw, ch) = CanvasSize();
        var step = shift ? 10 : 1;

        if (key == Key.Escape)
        {
            if (_mode != Mode.None)
            {
                if (_moved)
                {
                    _document.Undo();
                }

                EndDrag();
            }
            else if (_document.Selection.Count > 0)
            {
                _document.ClearSelection();
            }
            else
            {
                ExitRequested?.Invoke();
            }

            return true;
        }

        if (_mode != Mode.None)
        {
            return false;
        }

        switch (key)
        {
            case Key.Delete:
                return _document.DeleteSelected() >= 0;
            case Key.Left when !ctrl:
                return Nudge(-step, 0, cw, ch);
            case Key.Right when !ctrl:
                return Nudge(step, 0, cw, ch);
            case Key.Up when !ctrl:
                return Nudge(0, -step, cw, ch);
            case Key.Down when !ctrl:
                return Nudge(0, step, cw, ch);
            case Key.D when ctrl:
                _document.DuplicateSelected();
                return true;
            case Key.Z when ctrl && shift:
            case Key.Y when ctrl:
                _document.Redo();
                return true;
            case Key.Z when ctrl:
                _document.Undo();
                return true;
            case Key.A when ctrl:
                _document.SelectAll();
                return true;
            default:
                return false;
        }
    }

    private bool Nudge(double dx, double dy, double cw, double ch)
    {
        if (_document.Selection.Count == 0 || cw <= 0 || ch <= 0)
        {
            return false;
        }

        _document.Nudge(dx, dy, cw, ch);
        return true;
    }

    // ─────────────────────── commands used by the toolbar ───────────────────────

    internal void Align(AlignMode mode)
    {
        var (cw, ch) = CanvasSize();
        Run(() => _document.Align(mode, BoundsOf, cw, ch));
    }

    internal void Distribute(bool horizontal)
    {
        var (cw, ch) = CanvasSize();
        Run(() => _document.Distribute(horizontal, BoundsOf, cw, ch));
    }

    internal void ApplyPreset(Anchor anchor)
    {
        var (cw, ch) = CanvasSize();
        Run(() => _document.ApplyPreset(anchor, cw, ch));
    }

    // ───────────────────────────── plumbing ─────────────────────────────

    private void OnContentChanged()
    {
        // Drag steps arrive once per mouse move (up to 1000 Hz with some mice), so they skip the full
        // re-apply of every element: a move only shifts offsets, a resize only changes one element.
        // Undo (Esc mid-drag) swaps in cloned elements, so both paths first check the hosts still hold them.
        if (_mode == Mode.Move && _moved && HostsHold(_document.SelectedElements))
        {
            _window.Relocate();
        }
        else if (_mode == Mode.Resize && _moved && _resizeId is { } id && _document.Find(id) is { } resized
                 && HostsHold([resized]) && _window.Reapply(id))
        {
            _window.UpdateLayout();
        }
        else
        {
            _applyLayout();
            _window.UpdateLayout();
        }

        Redraw();
    }

    private bool HostsHold(IEnumerable<Element> elements)
        => elements.All(e => _window.Hosts.Any(h => ReferenceEquals(h.Element, e)));

    /// <summary>Runs an operation and makes sure the chrome is repainted even when it raised no change.</summary>
    private void Run(Action operation)
    {
        var before = _redraws;
        operation();
        if (_redraws == before)
        {
            Redraw();
        }
    }

    /// <summary>Repaints when any element's bounds or the selection changed since the last paint.</summary>
    internal void Refresh()
    {
        if (!_disposed && Signature() != _signature)
        {
            Redraw();
        }
    }

    private int Signature()
    {
        var hash = new HashCode();
        foreach (var host in _window.Hosts)
        {
            hash.Add(host.Element.Id);
            hash.Add(host.Bounds);
        }

        foreach (var id in _document.Selection)
        {
            hash.Add(id);
        }

        return hash.ToHashCode();
    }

    private (double Width, double Height) CanvasSize()
    {
        if (_window.Display?.WorkArea is { } area)
        {
            return (area.Width, area.Height);
        }

        var w = _window.Width;
        var h = _window.Height;
        return (double.IsNaN(w) ? 0 : w, double.IsNaN(h) ? 0 : h);
    }

    private IReadOnlyList<HitTarget> Targets() =>
        _window.Hosts
            .Where(h => h.Bounds.Width > 0 && h.Bounds.Height > 0)
            .Select(h => new HitTarget(h.Element.Id, h.Bounds))
            .ToList();

    /// <summary>The selection's bounding box in screen DIPs, or null when nothing visible is selected.</summary>
    internal LayoutRect? SelectionScreenBounds()
    {
        var rects = _document.Selection.Select(BoundsOf).OfType<LayoutRect>().ToList();
        if (rects.Count == 0)
        {
            return null;
        }

        var union = EditorHitTest.Union(rects);
        var area = _window.Display?.WorkArea ?? new LayoutRect(_window.Left, _window.Top, 0, 0);
        return union with { Left = union.Left + area.Left, Top = union.Top + area.Top };
    }

    private LayoutRect? BoundsOf(string id)
    {
        var host = _window.Hosts.FirstOrDefault(h => h.Element.Id == id);
        return host is { Bounds: { Width: > 0, Height: > 0 } bounds } ? bounds : null;
    }

    // ───────────────────────────── painting ─────────────────────────────

    private void Redraw()
    {
        if (_disposed)
        {
            return;
        }

        _redraws++;
        var layer = _window.Adorners;
        layer.Children.Clear();
        var (cw, ch) = CanvasSize();

        if (cw > 2 && ch > 2)
        {
            Add(layer, Box(new LayoutRect(1, 1, cw - 2, ch - 2), Alpha(Accent, 150), 1, null, dashed: true));
        }

        var selected = _document.Selection
            .Select(id => (Id: id, Bounds: BoundsOf(id)))
            .Where(s => s.Bounds is not null)
            .Select(s => (s.Id, Bounds: s.Bounds!.Value))
            .ToList();

        foreach (var (_, bounds) in selected)
        {
            Add(layer, Box(bounds, new SolidColorBrush(Accent), 1.5, Alpha(Accent, 28)));
        }

        if (selected.Count > 1)
        {
            Add(layer, Box(EditorHitTest.Union(selected.Select(s => s.Bounds)), Alpha(Accent, 200), 1, null, dashed: true));
        }
        else if (selected.Count == 1)
        {
            DrawGripsAndLabel(layer, selected[0].Id, selected[0].Bounds, cw, ch);
        }

        if (_guideX is { } gx)
        {
            Add(layer, Guide(gx, 0, gx, ch));
        }

        if (_guideY is { } gy)
        {
            Add(layer, Guide(0, gy, cw, gy));
        }

        if (_marquee is { } m)
        {
            Add(layer, Box(m, new SolidColorBrush(Accent), 1, Alpha(Accent, 36)));
        }

        if (cw > 0)
        {
            var banner = Pill(BannerText);
            banner.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(banner, Math.Max(8, (cw - banner.DesiredSize.Width) / 2));
            Canvas.SetTop(banner, 14);
            Add(layer, banner);
        }

        _signature = Signature();
    }

    private void DrawGripsAndLabel(Canvas layer, string id, LayoutRect bounds, double cw, double ch)
    {
        var element = _document.Find(id);
        if (element is null)
        {
            return;
        }

        foreach (var (handle, x, y) in EditorHitTest.HandlePoints(bounds))
        {
            if (!ResizePolicy.Allows(element.Type, handle))
            {
                continue;
            }

            var grip = new Rectangle
            {
                Width = GripSize,
                Height = GripSize,
                RadiusX = 2,
                RadiusY = 2,
                Fill = Brushes.White,
                Stroke = new SolidColorBrush(Accent),
                StrokeThickness = 1.5,
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(grip, x - GripSize / 2);
            Canvas.SetTop(grip, y - GripSize / 2);
            Add(layer, grip);
        }

        var scale = _window.Scale > 0 ? _window.Scale : 1;
        var name = string.IsNullOrWhiteSpace(element.Name) ? element.Type.DisplayName() : element.Name;
        var label = Pill($"{name}　{Math.Round(bounds.Width / scale)} × {Math.Round(bounds.Height / scale)}");
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var top = bounds.Top - label.DesiredSize.Height - 8;
        if (top < 4)
        {
            top = Math.Min(bounds.Bottom + 8, Math.Max(4, ch - label.DesiredSize.Height - 4));
        }

        Canvas.SetLeft(label, Math.Clamp(bounds.Left, 4, Math.Max(4, cw - label.DesiredSize.Width - 4)));
        Canvas.SetTop(label, top);
        Add(layer, label);
    }

    private static void Add(Canvas layer, UIElement child)
    {
        child.IsHitTestVisible = false;
        layer.Children.Add(child);
    }

    private static Rectangle Box(LayoutRect r, Brush stroke, double thickness, Brush? fill, bool dashed = false)
    {
        var rect = new Rectangle
        {
            Width = Math.Max(0, r.Width),
            Height = Math.Max(0, r.Height),
            Stroke = stroke,
            StrokeThickness = thickness,
            Fill = fill,
        };
        if (dashed)
        {
            rect.StrokeDashArray = new DoubleCollection { 4, 3 };
        }

        Canvas.SetLeft(rect, r.Left);
        Canvas.SetTop(rect, r.Top);
        return rect;
    }

    private static Line Guide(double x1, double y1, double x2, double y2) => new()
    {
        X1 = x1,
        Y1 = y1,
        X2 = x2,
        Y2 = y2,
        Stroke = new SolidColorBrush(GuideColor),
        StrokeThickness = 1,
        SnapsToDevicePixels = true,
    };

    private static Border Pill(string text) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x20, 0x20, 0x20)),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(9, 3, 9, 3),
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 },
    };

    private static SolidColorBrush Alpha(Color color, byte alpha) =>
        new(Color.FromArgb(alpha, color.R, color.G, color.B));

    private static Brush GridBrush()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), 1);
        var tile = new GeometryDrawing(Brushes.Transparent, pen, new RectangleGeometry(new Rect(0, 0, GridStep, GridStep)));
        var brush = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, GridStep, GridStep),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, GridStep, GridStep),
            ViewboxUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    // ───────────────────────────── events ─────────────────────────────

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var layer = _window.Adorners;
        layer.Focus();
        PointerDown(e.GetPosition(layer), Keyboard.Modifiers);
        layer.CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e) =>
        PointerMove(e.GetPosition(_window.Adorners), Keyboard.Modifiers);

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        PointerUp(e.GetPosition(_window.Adorners));
        _window.Adorners.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void OnLostCapture(object sender, MouseEventArgs e)
    {
        if (_mode != Mode.None)
        {
            EndDrag();
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _refreshTimer.Stop();
        var layer = _window.Adorners;
        layer.MouseLeftButtonDown -= OnMouseDown;
        layer.MouseMove -= OnMouseMove;
        layer.MouseLeftButtonUp -= OnMouseUp;
        layer.LostMouseCapture -= OnLostCapture;
        _window.PreviewKeyDown -= OnKeyDown;
        _document.SelectionChanged -= Redraw;
        _document.ContentChanged -= OnContentChanged;
        layer.ReleaseMouseCapture();
        layer.Children.Clear();
        layer.Background = _savedBackground;
        layer.Cursor = _savedCursor;
        layer.Focusable = false;
    }
}
