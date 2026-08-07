using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LyricOverlay.Core.Configuration;

namespace LyricOverlay.App;

/// <summary>
/// Shared base for all overlay element visuals: drag-to-move, selection box, config
/// application, and visibility rules. Subclasses provide type-specific content and
/// rendering.
/// </summary>
public abstract class OverlayVisual
{
    private const double ResizeHandleSize = 12;

    private readonly Canvas _canvas;
    private readonly Action _onLayoutChanged;

    private bool _dragging;
    private Point _dragStart;
    private double _dragOriginX;
    private double _dragOriginY;

    private bool _resizing;
    private Point _resizeStart;
    private double _resizeStartHeight;
    private double _resizeStartWidth;
    private ResizeCorner _resizeCorner;

    protected OverlayVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
    {
        Config = config;
        _canvas = canvas;
        _onLayoutChanged = onLayoutChanged;
        Root = new Grid();
        Root.LayoutUpdated += (_, _) => RepositionIfWidthChanged();
    }

    /// <summary>Config this visual renders; the source of truth for all properties.</summary>
    public ElementConfig Config { get; }

    /// <summary>Label shown in the edit panel for this element type.</summary>
    public virtual string DisplayName => $"元素（{Config.Id}）";

    /// <summary>Top-level element container placed on the overlay canvas.</summary>
    public Grid Root { get; }

    /// <summary>Whether this element has real content to show right now (lyrics: a loaded document).</summary>
    public abstract bool HasContent { get; }

    /// <summary>
    /// Whether Config.X is the element's horizontal alignment anchor instead of its top-left
    /// corner. Types whose width follows their content (karaoke line, title+artist) opt in so
    /// content-driven size changes keep the aligned point (left edge, center, or right edge)
    /// fixed instead of growing from the top-left corner.
    /// </summary>
    protected virtual bool PositionAnchorsToAlignment => false;

    /// <summary>Anchor position as a fraction of the element width: 0 = left edge, 1 = right edge, 0.5 = center.</summary>
    private double AnchorFraction => Config.Alignment switch
    {
        "Left" => 0,
        "Right" => 1,
        _ => 0.5,
    };

    private double _lastPositionedWidth = double.NaN;

    /// <summary>
    /// Adds content (before the selection box so it stays on top) and wires drag events.
    /// Must be called by subclass constructors once the content is built.
    /// </summary>
    protected void AttachContent(UIElement content)
    {
        Root.Children.Add(content);
        AddSelectionBox();
    }

    /// <summary>Applies every property derived from <see cref="Config"/> (position, opacity, fonts...).</summary>
    public virtual void ApplyConfig()
    {
        Root.Opacity = Config.Opacity;
        ApplyPosition();
    }

    /// <summary>
    /// Positions the root so Config.X is its top-left corner, or — for anchored types — so
    /// the alignment anchor (left edge, center, or right edge) sits exactly at Config.X.
    /// </summary>
    private void ApplyPosition()
    {
        var x = Config.X;
        if (PositionAnchorsToAlignment)
        {
            x -= AnchorFraction * Root.ActualWidth;
        }

        _lastPositionedWidth = Root.ActualWidth;
        Canvas.SetLeft(Root, x);
        Canvas.SetTop(Root, Config.Y);
    }

    /// <summary>
    /// Re-anchors the element after a layout pass when its rendered width changed (e.g. the
    /// karaoke line or the title text changed length): the aligned anchor stays put, so the
    /// element shifts instead of growing from its top-left corner.
    /// </summary>
    private void RepositionIfWidthChanged()
    {
        if (PositionAnchorsToAlignment && Math.Abs(Root.ActualWidth - _lastPositionedWidth) > 0.5)
        {
            ApplyPosition();
        }
    }

    /// <summary>Refreshes whether the element is shown, based on host state and own content.</summary>
    public void RefreshVisibility(bool ypmAvailable, bool hasTrack)
        => Root.Visibility = ypmAvailable && hasTrack && Config.Visible && HasContent
            ? Visibility.Visible
            : Visibility.Collapsed;

    /// <summary>Shows or hides the selection box and resize handles (edit mode).</summary>
    public void SetSelected(bool selected)
    {
        SelectionBox.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        foreach (var handle in _resizeHandles)
        {
            handle.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    protected void BeginDrag(MouseButtonEventArgs e)
    {
        e.Handled = true;
        _dragging = true;
        _dragStart = e.GetPosition(_canvas);
        _dragOriginX = Config.X;
        _dragOriginY = Config.Y;
        Root.CaptureMouse();
    }

    protected void ContinueDrag(MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(_canvas);
        var delta = current - _dragStart;
        var x = Clamp(_dragOriginX + delta.X, MinAnchorX(), MaxAnchorX());
        var y = Clamp(_dragOriginY + delta.Y, 0, Math.Max(0, _canvas.ActualHeight - Root.ActualHeight));
        Config.X = x;
        Config.Y = y;
        ApplyPosition();
    }

    /// <summary>Smallest Config.X that keeps the element inside the canvas: the anchor itself (anchored) or 0.</summary>
    private double MinAnchorX()
    {
        if (!PositionAnchorsToAlignment)
        {
            return 0;
        }

        return AnchorFraction * Root.ActualWidth;
    }

    /// <summary>Largest Config.X that keeps the element inside the canvas: anchor minus its offset from the right edge.</summary>
    private double MaxAnchorX()
    {
        if (!PositionAnchorsToAlignment)
        {
            return Math.Max(0, _canvas.ActualWidth - Root.ActualWidth);
        }

        return Math.Max(MinAnchorX(), _canvas.ActualWidth - (1 - AnchorFraction) * Root.ActualWidth);
    }

    protected void EndDrag()
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        Root.ReleaseMouseCapture();
        _onLayoutChanged();
    }

    private void AddSelectionBox()
    {
        SelectionBox = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0xFF, 0x44, 0xAA, 0xFF)),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            RadiusX = 3,
            RadiusY = 3,
            Margin = new Thickness(-7),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        Root.Children.Add(SelectionBox);
        foreach (var corner in new[]
                 {
                     ResizeCorner.TopLeft, ResizeCorner.TopRight,
                     ResizeCorner.BottomLeft, ResizeCorner.BottomRight,
                 })
        {
            Root.Children.Add(CreateResizeHandle(corner));
        }

        Root.MouseLeftButtonDown += (_, e) => BeginDrag(e);
        Root.MouseMove += (_, e) => ContinueDrag(e);
        Root.MouseMove += (_, e) => ContinueResize(e);
        Root.MouseLeftButtonUp += (_, _) => EndDrag();
        Root.MouseLeftButtonUp += (_, _) => EndResize();
    }

    private Border CreateResizeHandle(ResizeCorner corner)
    {
        var handle = new Border
        {
            Width = ResizeHandleSize,
            Height = ResizeHandleSize,
            Background = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x44, 0xAA, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(-ResizeHandleSize / 2),
            Cursor = corner is ResizeCorner.TopLeft or ResizeCorner.BottomRight
                ? Cursors.SizeNWSE
                : Cursors.SizeNESW,
            Visibility = Visibility.Collapsed,
        };
        switch (corner)
        {
            case ResizeCorner.TopLeft:
                handle.HorizontalAlignment = HorizontalAlignment.Left;
                handle.VerticalAlignment = VerticalAlignment.Top;
                break;
            case ResizeCorner.TopRight:
                handle.HorizontalAlignment = HorizontalAlignment.Right;
                handle.VerticalAlignment = VerticalAlignment.Top;
                break;
            case ResizeCorner.BottomLeft:
                handle.HorizontalAlignment = HorizontalAlignment.Left;
                handle.VerticalAlignment = VerticalAlignment.Bottom;
                break;
            case ResizeCorner.BottomRight:
                handle.HorizontalAlignment = HorizontalAlignment.Right;
                handle.VerticalAlignment = VerticalAlignment.Bottom;
                break;
        }

        handle.MouseLeftButtonDown += (_, e) => BeginResize(corner, e);
        _resizeHandles.Add(handle);
        return handle;
    }

    private void BeginResize(ResizeCorner corner, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _resizing = true;
        _resizeCorner = corner;
        _resizeStart = e.GetPosition(_canvas);
        _resizeStartHeight = Root.ActualHeight;
        _resizeStartWidth = Root.ActualWidth;
        Root.CaptureMouse();
    }

    private void ContinueResize(MouseEventArgs e)
    {
        if (!_resizing || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(_canvas);
        var dx = current.X - _resizeStart.X;
        var dy = current.Y - _resizeStart.Y;
        var (dw, dh) = _resizeCorner switch
        {
            ResizeCorner.BottomRight => (dx, dy),
            ResizeCorner.BottomLeft => (-dx, dy),
            ResizeCorner.TopRight => (dx, -dy),
            _ => (-dx, -dy),
        };

        double shiftX;
        double shiftY;
        if (PositionAnchorsToAlignment)
        {
            var anchor = AnchorFraction;
            var isLeft = _resizeCorner is ResizeCorner.TopLeft or ResizeCorner.BottomLeft;
            var scale = (anchor == 0 && isLeft) || (anchor == 1 && !isLeft)
                ? 1.0
                : isLeft
                    ? 1.0 / anchor
                    : 1.0 / (1.0 - anchor);
            var (sx, sy) = ElementResizePolicy.ApplyResize(
                Config, _resizeCorner, dw * scale, dh, _resizeStartHeight, _resizeStartWidth);
            shiftX = anchor == 0 && isLeft
                ? sx
                : anchor == 1 && !isLeft
                    ? dw
                    : 0;
            shiftY = sy;
        }
        else
        {
            (shiftX, shiftY) = ElementResizePolicy.ApplyResize(
                Config, _resizeCorner, dw, dh, _resizeStartHeight, _resizeStartWidth);
        }

        var x = Clamp(Config.X + shiftX, MinAnchorX(), MaxAnchorX());
        var y = Clamp(Config.Y + shiftY, 0, Math.Max(0, _canvas.ActualHeight - 1));
        Config.X = x;
        Config.Y = y;
        ApplyConfig();
    }

    private void EndResize()
    {
        if (!_resizing)
        {
            return;
        }

        _resizing = false;
        Root.ReleaseMouseCapture();
        _onLayoutChanged();
    }

    protected static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);

    private readonly List<Border> _resizeHandles = new();

    private Rectangle SelectionBox { get; set; } = null!;

    protected static Brush ParseColor(string value)
        => TryParseColor(value, out var color) ? new SolidColorBrush(color) : Brushes.White;

    public static bool TryParseColor(string? value, out Color color)
    {
        try
        {
            color = (Color)ColorConverter.ConvertFromString(value);
            return true;
        }
        catch (FormatException)
        {
            color = Colors.White;
            return false;
        }
    }
}
