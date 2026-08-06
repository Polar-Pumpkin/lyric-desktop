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
    private readonly Canvas _canvas;
    private readonly Action _onLayoutChanged;

    private bool _dragging;
    private Point _dragStart;
    private double _dragOriginX;
    private double _dragOriginY;

    protected OverlayVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
    {
        Config = config;
        _canvas = canvas;
        _onLayoutChanged = onLayoutChanged;
        Root = new Grid();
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
        Canvas.SetLeft(Root, Config.X);
        Canvas.SetTop(Root, Config.Y);
    }

    /// <summary>Refreshes whether the element is shown, based on host state and own content.</summary>
    public void RefreshVisibility(bool ypmAvailable, bool hasTrack)
        => Root.Visibility = ypmAvailable && hasTrack && Config.Visible && HasContent
            ? Visibility.Visible
            : Visibility.Collapsed;

    /// <summary>Shows or hides the selection box (edit mode).</summary>
    public void SetSelected(bool selected)
        => SelectionBox.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;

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
        var x = Clamp(_dragOriginX + delta.X, 0, Math.Max(0, _canvas.ActualWidth - Root.ActualWidth));
        var y = Clamp(_dragOriginY + delta.Y, 0, Math.Max(0, _canvas.ActualHeight - Root.ActualHeight));
        Config.X = x;
        Config.Y = y;
        Canvas.SetLeft(Root, x);
        Canvas.SetTop(Root, y);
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
        Root.MouseLeftButtonDown += (_, e) => BeginDrag(e);
        Root.MouseMove += (_, e) => ContinueDrag(e);
        Root.MouseLeftButtonUp += (_, _) => EndDrag();
    }

    protected static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);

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
