using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using LyricOverlay.Core;
using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.App;

/// <summary>
/// Shared base for all overlay element visuals: drag-to-move, selection box, config
/// application, and visibility rules. Subclasses provide type-specific content and
/// rendering.
/// </summary>
public abstract class OverlayVisual
{
    private const double ResizeHandleSize = 12;

    /// <summary>Drag distance (DIPs) within which positions snap to alignment candidates.</summary>
    private const double SnapDistance = 8;

    /// <summary>Opacity multiplier applied to elements hidden by config while edit mode ghosts them.</summary>
    private const double GhostOpacity = 0.35;

    /// <summary>Color of the dashed alignment guides shown while snapping during a drag.</summary>
    private static readonly Color GuideColor = Color.FromArgb(0xFF, 0x44, 0xAA, 0xFF);

    /// <summary>Color of the dashed placeholder box drawn around hidden (ghosted) elements.</summary>
    private static readonly Color GhostColor = Color.FromArgb(0x88, 0xAA, 0xAA, 0xAA);

    /// <summary>Shared drop shadow cast by every element's content while the global setting is on.</summary>
    private static readonly DropShadowEffect ContentShadow = CreateContentShadow();

    private const double ShadowBaseBlur = 6;
    private const double ShadowBaseOpacity = 0.6;
    private const double ShadowDepth = 1;

    /// <summary>Dynamics channels below this count as at rest: presentation restores once instead of dirtying every frame.</summary>
    private const float DynamicsRestEpsilon = 0.01f;

    // Tuned dynamics gains (at global Intensity 1, channels 0..1): the scale breathing
    // stays subtle (PRD ±1~2% at the top of the slider range) while the glow riding on
    // the shadow carrier is more legible.
    private const double BreathScaleGain = 0.015;
    private const double PulseScaleGain = 0.04;
    private const double BreathBlurGain = 12.0;
    private const double PulseBlurGain = 18.0;
    private const double BreathOpacityGain = 0.2;
    private const double PulseOpacityGain = 0.25;
    private const double GlowMaxOpacity = 0.95;

    private readonly Canvas _canvas;
    private readonly Action _onLayoutChanged;
    private UIElement? _content;

    private bool _dragging;
    private Point _dragStart;
    private double _dragOriginX;
    private double _dragOriginY;
    private double _renderedLeft;
    private double _renderedTop;

    private bool _resizing;
    private Point _resizeStart;
    private ResizeHandle _resizeHandle;
    private ElementResizeGesture? _resizeGesture;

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
    public virtual string DisplayName => DisplayNameOf("元素", Config);

    /// <summary>
    /// Composes the editor label: the user's custom instance name when set, otherwise
    /// the type label plus the generated id.
    /// </summary>
    protected static string DisplayNameOf(string typeLabel, ElementConfig config)
        => config.Name.Length > 0 ? config.Name : $"{typeLabel}（{config.Id}）";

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
    public virtual bool PositionAnchorsToAlignment => false;

    /// <summary>Anchor position as a fraction of the element width: 0 = left edge, 1 = right edge, 0.5 = center.
    /// Only aligned text elements have a configurable alignment; everything else anchors by center.</summary>
    public double AnchorFraction => Config is AlignedTextElementConfig text
        ? text.Alignment switch
        {
            ElementAlignment.Left => 0,
            ElementAlignment.Right => 1,
            _ => 0.5,
        }
        : 0.5;

    /// <summary>
    /// Provides the other elements a drag may snap and align to; wired by the host window.
    /// Null disables snapping (nothing to snap against).
    /// </summary>
    public Func<IEnumerable<OverlayVisual>>? SnapTargetProvider { get; set; }

    /// <summary>
    /// Peer elements that move rigidly together with this one during a drag (the rest of
    /// the multi-selection); wired by the host window. Null or empty = solo drag.
    /// </summary>
    public Func<IEnumerable<OverlayVisual>>? DragPeersProvider { get; set; }

    /// <summary>Raised when an interactive move/resize gesture starts (drag or corner resize), so the host can snapshot undo state.</summary>
    public event EventHandler? EditGestureStarted;

    /// <summary>Raised when the gesture ends, so the host can refresh coordinate displays and persist.</summary>
    public event EventHandler? EditGestureEnded;

    /// <summary>Whether edit mode currently forces this element visible (hidden ones as ghosts).</summary>
    public bool EditModeActive { get; private set; }

    /// <summary>
    /// Switches the edit-mode presentation on the visual. The host re-runs
    /// <see cref="RefreshVisibility"/> right after, which decides ghosting and visibility.
    /// </summary>
    public void SetEditMode(bool active)
    {
        if (EditModeActive == active)
        {
            return;
        }

        EditModeActive = active;
        if (!active)
        {
            GhostBox.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>The element's current rendered rectangle in canvas coordinates (z-order, align, marquee hit tests).</summary>
    public ElementBounds RenderedBounds => new(Canvas.GetLeft(Root), Canvas.GetTop(Root), Root.ActualWidth, Root.ActualHeight);

    /// <summary>Moves the element by a delta from its current rendered position, clamped into the canvas (anchor-aware).</summary>
    public void MoveBy(double dx, double dy) => MoveToRendered(_renderedLeft + dx, _renderedTop + dy);

    /// <summary>
    /// Moves the element so its rendered top-left lands on the given canvas point, clamped
    /// into the canvas; anchor-aware, so aligned types keep Config.X as the anchor point.
    /// </summary>
    public void MoveToRendered(double left, double top)
    {
        var anchorOffset = PositionAnchorsToAlignment ? AnchorFraction * Root.ActualWidth : 0;
        Config.X = Clamp(left + anchorOffset, MinAnchorX(), MaxAnchorX());
        Config.Y = Clamp(top, 0, Math.Max(0, _canvas.ActualHeight - Root.ActualHeight));
        ApplyPosition();
    }

    private double _lastPositionedWidth = double.NaN;

    /// <summary>
    /// Adds content (before the selection box so it stays on top) and wires drag events.
    /// Must be called by subclass constructors once the content is built.
    /// </summary>
    protected void AttachContent(UIElement content)
    {
        _content = content;
        Root.Children.Add(content);
        AddSelectionBox();
    }

    /// <summary>Applies every property derived from <see cref="Config"/> (position, opacity, fonts...).</summary>
    public virtual void ApplyConfig()
    {
        ApplyOpacity();
        ApplyShadow();
        ApplyPosition();
    }

    /// <summary>Root opacity from config; hidden elements render dimmed while edit mode ghosts them.</summary>
    private void ApplyOpacity()
        => Root.Opacity = EditModeActive && !Config.Visible ? Config.Opacity * GhostOpacity : Config.Opacity;

    /// <summary>Global shadow setting from the settings page; applies to all elements.</summary>
    public bool GlobalShowShadow { get; set; } = true;

    /// <summary>Global outline setting from the settings page; applies to all elements.</summary>
    public bool GlobalShowOutline { get; set; } = true;

    /// <summary>Global outline color from the settings page.</summary>
    public Color OutlineColor { get; set; } = Colors.Black;

    /// <summary>Global outline thickness in DIPs from the settings page; 0 means no outline.</summary>
    public double OutlineThickness { get; set; } = 2;

    /// <summary>
    /// Applies the global text outline to a text block: a stroke around the glyphs drawn
    /// under the block's own foreground, so fills like the karaoke sweep gradient stay intact.
    /// </summary>
    protected void ApplyTextOutline(StrokedTextBlock block)
        => block.ApplyOutline(
            GlobalShowOutline && OutlineThickness > 0,
            new SolidColorBrush(OutlineColor),
            OutlineThickness);

    /// <summary>Refreshes the content drop shadow from <see cref="GlobalShowShadow"/>.</summary>
    private void ApplyShadow()
    {
        if (_content is not null)
        {
            _content.Effect = !GlobalShowShadow ? null
                : _dynamicsPresenting ? EnsureDynamicsShadow()
                : ContentShadow;
        }
    }

    private static DropShadowEffect CreateContentShadow()
    {
        var shadow = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = ShadowBaseBlur,
            ShadowDepth = ShadowDepth,
            Opacity = ShadowBaseOpacity,
        };
        shadow.Freeze();
        return shadow;
    }

    // ------------------------------------------------------------------
    // Audio-reactive dynamics (breath + pulse)
    // ------------------------------------------------------------------

    private DynamicsEnvelope? _dynamicsEnvelope;
    private SpectrumMonitor? _dynamicsMonitor;
    private Func<DynamicsConfig>? _dynamicsSettings;
    private ScaleTransform? _dynamicsScale;
    private DropShadowEffect? _dynamicsShadow;
    private double _dynamicsIntensity = 1.0;
    private bool _dynamicsPresenting;

    /// <summary>Whether this element currently subscribes to the audio features (drives capture demand).</summary>
    public bool WantsDynamics => Config.DynamicsMode != DynamicsMode.Off && Root.Visibility == Visibility.Visible;

    /// <summary>Wires the shared audio pipeline and the global dynamics settings; called by the host on registration.</summary>
    public void AttachDynamics(SpectrumMonitor monitor, Func<DynamicsConfig> settings)
    {
        _dynamicsMonitor = monitor;
        _dynamicsSettings = settings;
        _dynamicsEnvelope = new DynamicsEnvelope(settings().BreathWeight, settings().PulseWeight);
    }

    /// <summary>
    /// Per-frame dynamics driver: advances the breath/pulse envelope and applies the
    /// presentation while the element participates (global on, mode not off, live mode,
    /// visible). Anything else — pause, silence, edit mode, opt-out — feeds the envelope
    /// idle so the presentation eases back to the rest pose and stops dirtying frames.
    /// </summary>
    public void UpdateDynamics(double dtSeconds)
    {
        if (_dynamicsMonitor is null || _dynamicsSettings is null || _dynamicsEnvelope is null)
        {
            return;
        }

        var settings = _dynamicsSettings();
        _dynamicsEnvelope.BreathWeight = settings.BreathWeight;
        _dynamicsEnvelope.PulseWeight = settings.PulseWeight;

        var engaged = settings.Enabled
            && Config.DynamicsMode != DynamicsMode.Off
            && !EditModeActive
            && Root.Visibility == Visibility.Visible;

        var features = engaged ? _dynamicsMonitor.Features ?? AudioFeatures.Idle : AudioFeatures.Idle;
        var (breath, pulse) = _dynamicsEnvelope.Update(features, dtSeconds);
        if (breath > DynamicsRestEpsilon || pulse > DynamicsRestEpsilon)
        {
            if (engaged)
            {
                var intensity = Math.Clamp(settings.Intensity, DynamicsConfig.MinIntensity, DynamicsConfig.MaxIntensity);
                if (Config.DynamicsMode == DynamicsMode.Custom)
                {
                    intensity *= Math.Clamp(Config.DynamicsIntensity, 0.0, DynamicsConfig.MaxIntensity);
                }

                _dynamicsIntensity = intensity;
            }

            _dynamicsPresenting = true;
            ApplyDynamics(features, breath, pulse, _dynamicsIntensity, dtSeconds);
        }
        else if (_dynamicsPresenting)
        {
            _dynamicsPresenting = false;
            RestoreDynamicsRest();
        }
    }

    /// <summary>
    /// The audio-reactive presentation. The base applies the two shared channels — glow
    /// riding on the global shadow carrier (no invented glow when shadows are off) and a
    /// center-anchored scale pop — and subclasses may extend (color flow). Subclasses
    /// also get the raw feature snapshot for channels the envelope does not shape (bass).
    /// </summary>
    protected virtual void ApplyDynamics(AudioFeatures features, float breath, float pulse, double intensity, double dtSeconds)
    {
        var scale = 1.0 + intensity * (BreathScaleGain * breath + PulseScaleGain * pulse);
        if (_dynamicsScale is null)
        {
            _dynamicsScale = new ScaleTransform();
            Root.RenderTransformOrigin = new Point(0.5, 0.5);
            Root.RenderTransform = _dynamicsScale;
        }

        _dynamicsScale.ScaleX = scale;
        _dynamicsScale.ScaleY = scale;

        if (GlobalShowShadow)
        {
            var shadow = EnsureDynamicsShadow();
            if (_content is not null && !ReferenceEquals(_content.Effect, shadow))
            {
                _content.Effect = shadow;
            }

            shadow.BlurRadius = ShadowBaseBlur + intensity * (BreathBlurGain * breath + PulseBlurGain * pulse);
            shadow.Opacity = Math.Min(
                ShadowBaseOpacity + intensity * (BreathOpacityGain * breath + PulseOpacityGain * pulse), GlowMaxOpacity);
        }
    }

    private DropShadowEffect EnsureDynamicsShadow()
        => _dynamicsShadow ??= new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = ShadowBaseBlur,
            ShadowDepth = ShadowDepth,
            Opacity = ShadowBaseOpacity,
        };

    /// <summary>Returns every dynamics-driven property to its rest pose once the channels have settled.</summary>
    private void RestoreDynamicsRest()
    {
        if (_dynamicsScale is not null)
        {
            _dynamicsScale.ScaleX = 1.0;
            _dynamicsScale.ScaleY = 1.0;
        }

        if (_content is not null && ReferenceEquals(_content.Effect, _dynamicsShadow))
        {
            _content.Effect = GlobalShowShadow ? ContentShadow : null;
        }

        OnDynamicsRest();
    }

    /// <summary>Hook for subclasses to clear presentation state that outlives a frame (e.g. color boosts).</summary>
    protected virtual void OnDynamicsRest()
    {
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

        _renderedLeft = x;
        _renderedTop = Config.Y;
        _lastPositionedWidth = Root.ActualWidth;
        Canvas.SetLeft(Root, _renderedLeft);
        Canvas.SetTop(Root, _renderedTop);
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

    /// <summary>
    /// Places the element at a quick-position preset (see <see cref="DisplayLayout.PresetAnchor"/>),
    /// keeping it clear of the canvas edges. Uses the rendered size so the position is exact.
    /// </summary>
    public void ApplyPresetPosition(PresetPosition preset)
    {
        var (x, y) = DisplayLayout.PresetAnchor(
            preset,
            _canvas.ActualWidth, _canvas.ActualHeight,
            Root.ActualWidth, Root.ActualHeight,
            PositionAnchorsToAlignment,
            PositionAnchorsToAlignment ? AnchorFraction : 0);
        Config.X = Clamp(x, 0, Math.Max(0, _canvas.ActualWidth - 1));
        Config.Y = Clamp(y, 0, Math.Max(0, _canvas.ActualHeight - 1));
        ApplyConfig();
    }

    /// <summary>
    /// Applies a quick size preset (see <see cref="ElementSizePolicy"/>): stretches the
    /// type's size parameters to the canvas span and pins the element to the edge it
    /// fills — the left edge for a horizontal fill (the alignment anchor itself for
    /// anchored types), the top edge for a vertical fill. No-op for types without a
    /// matching dimension.
    /// </summary>
    public void ApplySizePreset(ElementSizePreset preset)
    {
        if (_canvas.ActualWidth <= 0 || _canvas.ActualHeight <= 0
            || !ElementSizePolicy.IsSupported(Config, preset))
        {
            return;
        }

        ElementSizePolicy.Apply(Config, preset, _canvas.ActualWidth, _canvas.ActualHeight);
        if (preset is ElementSizePreset.FillHorizontal or ElementSizePreset.FillBoth)
        {
            Config.X = PositionAnchorsToAlignment ? AnchorFraction * _canvas.ActualWidth : 0;
        }

        if (preset is ElementSizePreset.FillVertical or ElementSizePreset.FillBoth)
        {
            Config.Y = 0;
        }

        Config.X = Clamp(Config.X, MinAnchorX(), MaxAnchorX());
        Config.Y = Clamp(Config.Y, 0, Math.Max(0, _canvas.ActualHeight - 1));
        ApplyConfig();
    }

    /// <summary>Builds the element's font with its Western font first and the Chinese font as fallback.</summary>
    protected static FontFamily BuildFontFamily(TextElementConfig config)
    {
        var chinese = string.IsNullOrWhiteSpace(config.ChineseFontFamily)
            ? null
            : config.ChineseFontFamily.Trim();
        if (chinese is null || string.Equals(chinese, config.FontFamily, StringComparison.OrdinalIgnoreCase))
        {
            return new FontFamily(config.FontFamily);
        }

        return new FontFamily($"{config.FontFamily}, {chinese}");
    }

    protected static FontWeight BuildFontWeight(TextElementConfig config) => config.FontWeight switch
    {
        "Light" => FontWeights.Light,
        "SemiBold" => FontWeights.SemiBold,
        "Bold" => FontWeights.Bold,
        _ => FontWeights.Normal,
    };

    protected static FontStyle BuildFontStyle(TextElementConfig config) =>
        config.FontStyle == "Italic" ? FontStyles.Italic : FontStyles.Normal;

    /// <summary>
    /// Refreshes whether the element is shown, based on host state and its own content.
    /// Edit mode keeps every configured element visible — hidden ones as dimmed ghosts
    /// with a dashed placeholder box — so nothing becomes unselectable or unplaceable
    /// just because the player is offline, the track has no lyrics, or the element is
    /// switched off.
    /// </summary>
    public virtual void RefreshVisibility(bool ypmAvailable, bool hasTrack)
    {
        if (EditModeActive)
        {
            Root.Visibility = Visibility.Visible;
            ApplyOpacity();
            GhostBox.Visibility = Config.Visible ? Visibility.Collapsed : Visibility.Visible;
            return;
        }

        Root.Visibility = ypmAvailable && hasTrack && Config.Visible && HasContent
            ? Visibility.Visible
            : Visibility.Collapsed;
        ApplyOpacity();
        GhostBox.Visibility = Visibility.Collapsed;
    }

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
        _dragOriginX = _renderedLeft;
        _dragOriginY = _renderedTop;
        CaptureDragPeers();
        HideGuides();
        EditGestureStarted?.Invoke(this, EventArgs.Empty);
        Root.CaptureMouse();
    }

    /// <summary>Freezes the rendered positions of the multi-selection peers at drag start, so they move rigidly with this element.</summary>
    private void CaptureDragPeers()
    {
        _dragPeers = null;
        if (DragPeersProvider is null)
        {
            return;
        }

        _dragPeers = new List<(OverlayVisual Visual, double OriginX, double OriginY)>();
        foreach (var peer in DragPeersProvider())
        {
            if (!ReferenceEquals(peer, this))
            {
                _dragPeers.Add((peer, Canvas.GetLeft(peer.Root), Canvas.GetTop(peer.Root)));
            }
        }
    }

    protected void ContinueDrag(MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(_canvas);
        var delta = current - _dragStart;
        var targetLeft = _dragOriginX + delta.X;
        var targetTop = _dragOriginY + delta.Y;
        var (snapX, snapY, guideX, guideY) = ComputeSnap(targetLeft, targetTop);

        var anchorOffset = PositionAnchorsToAlignment ? AnchorFraction * Root.ActualWidth : 0;
        var x = Clamp(targetLeft + snapX + anchorOffset, MinAnchorX(), MaxAnchorX());
        var y = Clamp(targetTop + snapY, 0, Math.Max(0, _canvas.ActualHeight - Root.ActualHeight));
        Config.X = x;
        Config.Y = y;
        ApplyPosition();
        ShowGuides(guideX, guideY);

        if (_dragPeers is not null)
        {
            var groupDx = _renderedLeft - _dragOriginX;
            var groupDy = _renderedTop - _dragOriginY;
            foreach (var (peer, originX, originY) in _dragPeers)
            {
                peer.MoveToRendered(originX + groupDx, originY + groupDy);
            }
        }
    }

    /// <summary>
    /// Computes the horizontal/vertical snap adjustments and the guide positions for the
    /// element at the given rendered top-left, against the canvas edges, the canvas center,
    /// and the edges/centers of the other visible elements. The snap is recomputed from the
    /// drag target every move, so it sticks while within the threshold and releases without
    /// a jump once the pointer leaves it.
    /// </summary>
    private (double DeltaX, double DeltaY, double? GuideX, double? GuideY) ComputeSnap(double left, double top)
    {
        var width = Root.ActualWidth;
        var height = Root.ActualHeight;
        if (width <= 0 || height <= 0 || _canvas.ActualWidth <= 0 || _canvas.ActualHeight <= 0)
        {
            return (0, 0, null, null);
        }

        var xs = new List<double> { 0, _canvas.ActualWidth / 2, _canvas.ActualWidth };
        var ys = new List<double> { 0, _canvas.ActualHeight / 2, _canvas.ActualHeight };
        if (SnapTargetProvider is not null)
        {
            foreach (var target in SnapTargetProvider())
            {
                if (ReferenceEquals(target, this) || target.Root.Visibility != Visibility.Visible)
                {
                    continue;
                }

                var targetLeft = Canvas.GetLeft(target.Root);
                var targetTop = Canvas.GetTop(target.Root);
                var targetWidth = target.Root.ActualWidth;
                var targetHeight = target.Root.ActualHeight;
                if (targetWidth > 0)
                {
                    xs.Add(targetLeft);
                    xs.Add(targetLeft + targetWidth / 2);
                    xs.Add(targetLeft + targetWidth);
                }

                if (targetHeight > 0)
                {
                    ys.Add(targetTop);
                    ys.Add(targetTop + targetHeight / 2);
                    ys.Add(targetTop + targetHeight);
                }
            }
        }

        var ownXs = new[] { left, left + width / 2, left + width };
        var ownYs = new[] { top, top + height / 2, top + height };
        var snapX = SnapMath.Snap(ownXs, xs, SnapDistance);
        var snapY = SnapMath.Snap(ownYs, ys, SnapDistance);
        return (snapX.Delta, snapY.Delta, snapX.GuideLine, snapY.GuideLine);
    }

    private void ShowGuides(double? guideX, double? guideY)
    {
        if (guideX is not null)
        {
            var guide = EnsureGuide(true);
            guide.X1 = guideX.Value;
            guide.X2 = guideX.Value;
            guide.Y1 = 0;
            guide.Y2 = Math.Max(1, _canvas.ActualHeight);
            guide.Visibility = Visibility.Visible;
        }
        else if (_guideV is not null)
        {
            _guideV.Visibility = Visibility.Collapsed;
        }

        if (guideY is not null)
        {
            var guide = EnsureGuide(false);
            guide.Y1 = guideY.Value;
            guide.Y2 = guideY.Value;
            guide.X1 = 0;
            guide.X2 = Math.Max(1, _canvas.ActualWidth);
            guide.Visibility = Visibility.Visible;
        }
        else if (_guideH is not null)
        {
            _guideH.Visibility = Visibility.Collapsed;
        }
    }

    private void HideGuides()
    {
        if (_guideV is not null)
        {
            _guideV.Visibility = Visibility.Collapsed;
        }

        if (_guideH is not null)
        {
            _guideH.Visibility = Visibility.Collapsed;
        }
    }

    private Line EnsureGuide(bool vertical)
    {
        var guide = vertical ? _guideV : _guideH;
        if (guide is not null)
        {
            return guide;
        }

        guide = new Line
        {
            Stroke = new SolidColorBrush(GuideColor),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _canvas.Children.Add(guide);
        if (vertical)
        {
            _guideV = guide;
        }
        else
        {
            _guideH = guide;
        }

        return guide;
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
        _dragPeers = null;
        HideGuides();
        Root.ReleaseMouseCapture();
        EditGestureEnded?.Invoke(this, EventArgs.Empty);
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
        GhostBox = new Rectangle
        {
            Stroke = new SolidColorBrush(GhostColor),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            RadiusX = 3,
            RadiusY = 3,
            Margin = new Thickness(-7),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        Root.Children.Add(GhostBox);
        Root.Children.Add(SelectionBox);
        foreach (var handle in new[]
                 {
                     ResizeHandle.TopLeft, ResizeHandle.TopRight,
                     ResizeHandle.BottomLeft, ResizeHandle.BottomRight,
                     ResizeHandle.Top, ResizeHandle.Bottom,
                     ResizeHandle.Left, ResizeHandle.Right,
                 })
        {
            Root.Children.Add(CreateResizeHandle(handle));
        }

        Root.MouseLeftButtonDown += (_, e) => BeginDrag(e);
        Root.MouseMove += (_, e) => ContinueDrag(e);
        Root.MouseMove += (_, e) => ContinueResize(e);
        Root.MouseLeftButtonUp += (_, _) => EndDrag();
        Root.MouseLeftButtonUp += (_, _) => EndResize();
    }

    private Border CreateResizeHandle(ResizeHandle handle)
    {
        var grip = new Border
        {
            Width = ResizeHandleSize,
            Height = ResizeHandleSize,
            Background = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x44, 0xAA, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(-ResizeHandleSize / 2),
            Cursor = handle switch
            {
                ResizeHandle.TopLeft or ResizeHandle.BottomRight => Cursors.SizeNWSE,
                ResizeHandle.TopRight or ResizeHandle.BottomLeft => Cursors.SizeNESW,
                ResizeHandle.Top or ResizeHandle.Bottom => Cursors.SizeNS,
                _ => Cursors.SizeWE,
            },
            Visibility = Visibility.Collapsed,
        };
        grip.HorizontalAlignment = handle is ResizeHandle.TopLeft or ResizeHandle.BottomLeft or ResizeHandle.Left
            ? HorizontalAlignment.Left
            : handle is ResizeHandle.TopRight or ResizeHandle.BottomRight or ResizeHandle.Right
                ? HorizontalAlignment.Right
                : HorizontalAlignment.Center;
        grip.VerticalAlignment = handle is ResizeHandle.TopLeft or ResizeHandle.TopRight or ResizeHandle.Top
            ? VerticalAlignment.Top
            : handle is ResizeHandle.BottomLeft or ResizeHandle.BottomRight or ResizeHandle.Bottom
                ? VerticalAlignment.Bottom
                : VerticalAlignment.Center;

        grip.MouseLeftButtonDown += (_, e) => BeginResize(handle, e);
        _resizeHandles.Add(grip);
        return grip;
    }

    private void BeginResize(ResizeHandle handle, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _resizing = true;
        _resizeHandle = handle;
        _resizeStart = e.GetPosition(_canvas);
        _resizeGesture = new ElementResizeGesture();
        _resizeGesture.Start(
            Config, handle, PositionAnchorsToAlignment, AnchorFraction,
            Config.X, Config.Y, Root.ActualHeight, Root.ActualWidth);
        EditGestureStarted?.Invoke(this, EventArgs.Empty);
        Root.CaptureMouse();
    }

    private void ContinueResize(MouseEventArgs e)
    {
        if (!_resizing || _resizeGesture is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(_canvas);
        var dx = current.X - _resizeStart.X;
        var dy = current.Y - _resizeStart.Y;
        // Flipped signs on the left/top grips keep "positive delta = the element grows".
        // Edge grips carry zero on their passive axis, so they resize one dimension only.
        var (dw, dh) = _resizeHandle switch
        {
            ResizeHandle.BottomRight => (dx, dy),
            ResizeHandle.BottomLeft => (-dx, dy),
            ResizeHandle.TopRight => (dx, -dy),
            ResizeHandle.TopLeft => (-dx, -dy),
            ResizeHandle.Right => (dx, 0),
            ResizeHandle.Left => (-dx, 0),
            ResizeHandle.Top => (0, -dy),
            _ => (0, dy),
        };

        var (x, y) = _resizeGesture.Update(Config, dw, dh);
        Config.X = Clamp(x, MinAnchorX(), MaxAnchorX());
        Config.Y = Clamp(y, 0, Math.Max(0, _canvas.ActualHeight - 1));
        ApplyConfig();
    }

    private void EndResize()
    {
        if (!_resizing)
        {
            return;
        }

        _resizing = false;
        _resizeGesture = null;
        HideGuides();
        Root.ReleaseMouseCapture();
        EditGestureEnded?.Invoke(this, EventArgs.Empty);
        _onLayoutChanged();
    }

    protected static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);

    /// <summary>
    /// Blends a color toward white by <paramref name="t"/> in [0, 1] — the shared shape of
    /// the dynamics color channels (karaoke completed-fill brightness, progress sheen tint).
    /// </summary>
    protected static Color BlendTowardWhite(Color color, double t)
        => Color.FromArgb(
            color.A,
            (byte)Math.Min(255, color.R + (255 - color.R) * t),
            (byte)Math.Min(255, color.G + (255 - color.G) * t),
            (byte)Math.Min(255, color.B + (255 - color.B) * t));

    private readonly List<Border> _resizeHandles = new();

    private List<(OverlayVisual Visual, double OriginX, double OriginY)>? _dragPeers;

    private Line? _guideV;
    private Line? _guideH;

    private Rectangle SelectionBox { get; set; } = null!;

    private Rectangle GhostBox { get; set; } = null!;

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

/// <summary>
/// Typed overlay visual base: exposes <see cref="Config"/> as the concrete config type
/// so element code reads its own parameters without casts. The plain <see cref="OverlayVisual"/>
/// base keeps the shared interaction logic and the untyped <see cref="OverlayVisual.Config"/>.
/// </summary>
public abstract class OverlayVisual<TConfig> : OverlayVisual
    where TConfig : ElementConfig
{
    protected OverlayVisual(TConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
    }

    /// <summary>This element's config, typed as the concrete config class.</summary>
    public new TConfig Config => (TConfig)base.Config;
}
