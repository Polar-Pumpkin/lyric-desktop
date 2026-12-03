using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// Positions one renderer on the overlay canvas and owns everything common to all elements:
/// design-unit scaling, 9-grid placement, opacity, the drop shadow and the dynamics pop
/// (scale + glow). Renderers only draw content.
/// </summary>
public sealed class ElementHost
{
    internal const double GhostOpacityFactor = 0.35;
    internal const double ShadowBlur = 6;
    internal const double ShadowDepth = 1;
    internal const double ShadowOpacity = 0.6;
    internal const double GlowMaxOpacity = 0.95;
    private const double BreathScaleGain = 0.015;
    private const double PulseScaleGain = 0.04;
    private const double BreathBlurGain = 12.0;
    private const double PulseBlurGain = 18.0;
    private const double BreathOpacityGain = 0.2;
    private const double PulseOpacityGain = 0.25;

    private readonly Border _root = new() { Background = Brushes.Transparent };

    /// <summary>
    /// Alpha-1 fill: a per-pixel-alpha (layered) window passes input through fully transparent pixels,
    /// so an 交互元素 needs a barely-there background for wheel/click to land between its glyphs and bar.
    /// </summary>
    private static readonly SolidColorBrush HitBrush = CreateHitBrush();
    private readonly ScaleTransform _layoutScale = new(1, 1);
    private readonly ScaleTransform _pop = new(1, 1);
    private readonly DropShadowEffect _shadow = new()
    {
        Color = Colors.Black,
        BlurRadius = ShadowBlur,
        ShadowDepth = ShadowDepth,
        Opacity = ShadowOpacity,
    };

    private Element _element;
    private double _canvasWidth;
    private double _canvasHeight;
    private bool _shadowEnabled = true;
    private bool _shown;
    private double _lastPop = 1;

    public ElementHost(Element element, IElementRenderer renderer)
    {
        _element = element;
        Renderer = renderer;
        _root.Child = renderer.View;
        _root.LayoutTransform = _layoutScale;
        _root.RenderTransform = _pop;
        _root.RenderTransformOrigin = new Point(0.5, 0.5);
        _root.SizeChanged += (_, _) => Reposition();
        _root.Visibility = Visibility.Collapsed;
    }

    public Element Element => _element;

    /// <summary>Whether the whole frame catches the mouse (交互元素, ADR 0006) instead of only its drawn pixels.</summary>
    public bool HitSurface
    {
        get => ReferenceEquals(_root.Background, HitBrush);
        set
        {
            if (value != HitSurface)
            {
                _root.Background = value ? HitBrush : Brushes.Transparent;
            }
        }
    }

    private static SolidColorBrush CreateHitBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        brush.Freeze();
        return brush;
    }

    public IElementRenderer Renderer { get; }

    /// <summary>The element on the canvas (also the hit-test target for the editor).</summary>
    public FrameworkElement View => _root;

    /// <summary>Whether the element is currently drawn (content, visibility and edit ghosting resolved).</summary>
    public bool IsShown => _shown;

    /// <summary>Canvas rectangle in DIPs, from the last layout pass.</summary>
    public LayoutRect Bounds { get; private set; }

    /// <summary>Extra opacity factor from the 智能显隐 hover rule (ignored while editing).</summary>
    public double SmartOpacity { get; set; } = 1;

    /// <summary>Re-applies the element's configuration, theme and the display scale.</summary>
    public void Apply(Element element, RenderStyle style, double scale, double canvasWidth, double canvasHeight)
    {
        _element = element;
        _canvasWidth = canvasWidth;
        _canvasHeight = canvasHeight;
        _layoutScale.ScaleX = _layoutScale.ScaleY = scale > 0 ? scale : 1;
        _shadowEnabled = style.General.ShowShadow;

        var frame = element.Frame;
        _root.Width = frame.Width > 0 ? frame.Width : double.NaN;
        _root.Height = ElementCatalog.AutoHeight(element.Type) || frame.Height <= 0 ? double.NaN : frame.Height;

        Renderer.Apply(element, style);
        ResetShadow();
        Reposition();
    }

    /// <summary>Per-frame update: visibility, content and dynamics.</summary>
    public void Tick(FrameContext frame, double dynamicsIntensity)
    {
        var content = frame.Editing || Renderer.HasContent(frame);
        var shown = content && (_element.Visible || frame.Editing);
        if (shown != _shown)
        {
            _shown = shown;
            _root.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        }

        if (!shown)
        {
            return;
        }

        var opacity = Math.Clamp(_element.Opacity, 0, 1);
        if (frame.Editing && !_element.Visible)
        {
            opacity *= GhostOpacityFactor;
        }

        if (!frame.Editing)
        {
            opacity *= Math.Clamp(SmartOpacity, 0, 1);
        }

        if (Math.Abs(_root.Opacity - opacity) > 0.001)
        {
            _root.Opacity = opacity;
        }

        Renderer.Tick(frame);
        Renderer.ApplyDynamics(frame, dynamicsIntensity);
        ApplyPop(frame.Breath, frame.Pulse, dynamicsIntensity);
    }

    /// <summary>Recomputes the canvas position from the frame and the measured size.</summary>
    public void Reposition()
    {
        var scale = _layoutScale.ScaleX;
        var width = _root.ActualWidth * scale;
        var height = _root.ActualHeight * scale;
        Bounds = LayoutScale.Place(_element.Frame, width, height, _canvasWidth, _canvasHeight);
        Canvas.SetLeft(_root, Bounds.Left);
        Canvas.SetTop(_root, Bounds.Top);
    }

    private void ApplyPop(float breath, float pulse, double intensity)
    {
        var scale = intensity <= 0 ? 1 : 1 + intensity * (BreathScaleGain * breath + PulseScaleGain * pulse);
        if (Math.Abs(scale - _lastPop) > 0.0005)
        {
            _lastPop = scale;
            _pop.ScaleX = _pop.ScaleY = scale;
        }

        if (!_shadowEnabled)
        {
            return;
        }

        if (intensity <= 0)
        {
            ResetShadow();
            return;
        }

        _shadow.BlurRadius = ShadowBlur + intensity * (BreathBlurGain * breath + PulseBlurGain * pulse);
        _shadow.Opacity = Math.Min(ShadowOpacity + intensity * (BreathOpacityGain * breath + PulseOpacityGain * pulse), GlowMaxOpacity);
    }

    private void ResetShadow()
    {
        _root.Effect = _shadowEnabled ? _shadow : null;
        _shadow.BlurRadius = ShadowBlur;
        _shadow.Opacity = ShadowOpacity;
    }
}
