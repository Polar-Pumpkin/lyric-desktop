using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.App;

/// <summary>
/// Spectrum element: a bar visualizer of the system's live audio (ADR 0002). Every
/// instance shares the single <see cref="SpectrumMonitor"/> capture pipeline; this visual
/// only maps the latest frame onto its own bars — band count, sensitivity, smoothing and
/// colors are per-instance. Bars pool-rebuild on structural changes (count, direction,
/// mirror, size, colors) and only mutate geometry per frame, throttled to the configured
/// fps. Silence decays the bars to zero and fades them out; capture failure hides the
/// element outright. Edit mode animates deterministic sample bands so the element stays
/// placeable and tunable without audio.
/// </summary>
public sealed class SpectrumVisual : OverlayVisual<SpectrumConfig>
{
    /// <summary>Silence fade duration; bars must also have decayed below the floor before the fade starts.</summary>
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(200);

    private readonly SpectrumMonitor _monitor;
    private readonly SpectrumSmoother _smoother;
    private readonly Canvas _barsHost = new();
    private readonly List<Border> _bars = new();
    private readonly List<SolidColorBrush> _brushes = new();
    private readonly float[] _bandBuffer = new float[(int)SpectrumConfig.MaxBarCount];

    private (double Width, double Height, int BarCount, double Gap, SpectrumGrowth Growth, bool Mirror, string BaseColor, string GradientColor, bool UseGradient) _layout;
    private bool _layoutBuilt;
    private TimeSpan _lastApplyTime = TimeSpan.MinValue;
    private bool _sampleMode;

    public SpectrumVisual(SpectrumConfig config, Canvas canvas, Action onLayoutChanged, SpectrumMonitor monitor)
        : base(config, canvas, onLayoutChanged)
    {
        _monitor = monitor;
        _smoother = new SpectrumSmoother(Math.Max(1, config.BarCount), config.Smoothing);
        AttachContent(_barsHost);
    }

    public override string DisplayName => DisplayNameOf("频谱", Config);

    /// <summary>Whether there is anything to draw: live frames from the shared pipeline, or edit-mode samples.</summary>
    public override bool HasContent => _sampleMode || _monitor.Frame is not null;

    /// <summary>Switches edit-mode sample animation on/off (host decides; live capture is off in edit mode).</summary>
    public void SetSampleMode(bool enabled) => _sampleMode = enabled;

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        // AutoFill invariant (same floor as the resize policy): the box may never be
        // narrower than one pixel per bar plus gaps, so raising the bar count widens
        // the element instead of collapsing every bar to zero width.
        var minWidth = Config.BarCount + Math.Max(0, Config.BarCount - 1) * Math.Max(0, Config.Gap);
        Config.Width = Math.Clamp(
            Config.Width,
            Math.Max(ElementResizePolicy.MinSpectrumWidth, minWidth),
            ElementResizePolicy.MaxSpectrumWidth);
        Root.Width = Math.Max(1, Config.Width);
        Root.Height = Math.Max(1, Config.Height);
        _smoother.Smoothing = Math.Clamp(Config.Smoothing, 0.0, 1.0);
    }

    /// <summary>Frame hook: throttled to Config.Fps; decays, fades and re-lays the bars.</summary>
    public void UpdateFrame(TimeSpan renderingTime)
    {
        if (!EnsureFreshFrame(renderingTime, out var dt))
        {
            return;
        }

        EnsureLayout();

        ReadOnlySpan<float> bands;
        bool active;
        var bandCount = Math.Clamp(Config.BarCount, 1, (int)SpectrumConfig.MaxBarCount);
        if (_sampleMode)
        {
            bands = SpectrumSampleContent.Bands(renderingTime.TotalSeconds % 60.0, bandCount);
            active = true;
        }
        else
        {
            var frame = _monitor.Frame;
            Root.Visibility = Config.Visible && frame is not null
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (frame is null)
            {
                return;
            }

            SpectrumBandMapper.Map(
                frame,
                bandCount,
                SpectrumBandMapper.SensitivityToDbShift(Math.Clamp(Config.Sensitivity, SpectrumConfig.MinSensitivity, SpectrumConfig.MaxSensitivity)),
                _bandBuffer.AsSpan(0, bandCount));
            bands = _bandBuffer.AsSpan(0, bandCount);
            active = _monitor.IsActive;
        }

        UpdateBarGeometry(_smoother.Apply(bands, dt), active, dt);
    }

    /// <summary>Spectrum does not depend on the player state; live visibility follows the capture only.</summary>
    public override void RefreshVisibility(bool ypmAvailable, bool hasTrack)
    {
        if (EditModeActive)
        {
            base.RefreshVisibility(ypmAvailable, hasTrack);
            return;
        }

        Root.Visibility = Config.Visible && HasContent ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Applies the fps throttle; yields the seconds since the previous applied frame.</summary>
    private bool EnsureFreshFrame(TimeSpan renderingTime, out double dtSeconds)
    {
        var minimumIntervalMs = 1000.0 / Math.Clamp(Config.Fps, SpectrumConfig.AllowedFps[0], SpectrumConfig.AllowedFps[^1]);
        if (_lastApplyTime != TimeSpan.MinValue)
        {
            var elapsed = (renderingTime - _lastApplyTime).TotalMilliseconds;
            if (elapsed < minimumIntervalMs)
            {
                dtSeconds = 0;
                return false;
            }

            dtSeconds = Math.Clamp(elapsed / 1000.0, 0, 0.5);
        }
        else
        {
            dtSeconds = 1.0 / 60;
        }

        _lastApplyTime = renderingTime;
        return true;
    }

    private void EnsureLayout()
    {
        var layout = (Config.Width, Config.Height, Config.BarCount, Config.Gap, Config.Growth, Config.Mirror, Config.BaseColor, Config.GradientColor, Config.UseGradient);
        if (_layoutBuilt && layout.Equals(_layout) && _bars.Count > 0)
        {
            return;
        }

        _layout = layout;
        _layoutBuilt = true;
        RebuildBars();
    }

    /// <summary>Recreates the bar pool and per-band fill brushes for the current structure.</summary>
    private void RebuildBars()
    {
        foreach (var bar in _bars)
        {
            _barsHost.Children.Remove(bar);
        }

        _bars.Clear();
        _brushes.Clear();

        var bandCount = Math.Max(1, Config.BarCount);
        OverlayVisual.TryParseColor(Config.BaseColor, out var baseColor);
        OverlayVisual.TryParseColor(Config.GradientColor, out var gradientColor);
        for (var band = 0; band < bandCount; band++)
        {
            var fraction = bandCount > 1 ? (double)band / (bandCount - 1) : 0;
            var color = Config.UseGradient
                ? Color.FromRgb(
                    (byte)Math.Round(baseColor.R + (gradientColor.R - baseColor.R) * fraction),
                    (byte)Math.Round(baseColor.G + (gradientColor.G - baseColor.G) * fraction),
                    (byte)Math.Round(baseColor.B + (gradientColor.B - baseColor.B) * fraction))
                : baseColor;
            // Alpha comes from the base color's own alpha; the gradient keeps it.
            var brush = new SolidColorBrush(Color.FromArgb(
                baseColor.A,
                color.R,
                color.G,
                color.B));
            brush.Freeze();
            _brushes.Add(brush);
        }

        var total = Config.Mirror ? bandCount * 2 : bandCount;
        for (var i = 0; i < total; i++)
        {
            var bar = new Border
            {
                Background = _brushes[Config.Mirror ? i / 2 : i],
                Visibility = Visibility.Hidden,
            };
            _bars.Add(bar);
            _barsHost.Children.Add(bar);
        }
    }

    /// <summary>
    /// Mutates bar geometry from the smoothed band values (bars 2i/2i+1 share band i when
    /// mirrored). The min-bar floor applies only while audio is active: on silence the
    /// bars first decay to zero, then the whole bar canvas fades out (PRD semantics);
    /// bars collapse visually at length ~0 and the pool is hidden once the fade ends.
    /// </summary>
    private void UpdateBarGeometry(float[] bands, bool active, double dtSeconds)
    {
        var width = Root.ActualWidth;
        var height = Root.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var bandCount = bands.Length;
        var gap = Math.Max(0, Config.Gap);
        var floor = active ? Math.Clamp(Config.MinBarHeight, 0, 100) : 0;
        var radius = Math.Clamp(Config.BarRadius, 0, 100);
        var vertical = Config.Growth is SpectrumGrowth.Up or SpectrumGrowth.Down;

        // Length of the cross axis available to each bar.
        double cellLength;
        if (vertical)
        {
            cellLength = (width - (bandCount - 1) * gap) / bandCount;
        }
        else
        {
            cellLength = (height - (bandCount - 1) * gap) / bandCount;
        }

        var span = Config.Mirror ? 0.5 : 1.0;
        var maxGrow = Math.Max(0, (vertical ? height : width) * span - floor);
        var maxBand = MaxBand(bands);
        var barsDrawn = active || maxBand > 0.001f || _barsHost.Opacity > 0;

        for (var band = 0; band < bandCount; band++)
        {
            var value = Math.Clamp(bands[band], 0f, 1f);
            var growLength = floor + value * maxGrow;
            var offset = band * (cellLength + gap);

            for (var half = 0; half < (Config.Mirror ? 2 : 1); half++)
            {
                var bar = _bars[band * (Config.Mirror ? 2 : 1) + half];
                if (!barsDrawn)
                {
                    bar.Visibility = Visibility.Hidden;
                    continue;
                }

                // The corner on the mirror-axis side stays square so the two halves join
                // flush; rounded tips there would carve a lens-shaped gap along the axis.
                var roundStart = !Config.Mirror || half == 0;
                var roundEnd = !Config.Mirror || half == 1;
                bar.Visibility = Visibility.Visible;
                if (vertical)
                {
                    var centerY = height / 2;
                    var top = Config.Mirror
                        ? (half == 0 ? centerY - growLength : centerY)
                        : (Config.Growth == SpectrumGrowth.Up ? height - growLength : 0);
                    SetBar(bar, offset, top, cellLength, growLength, radius, horizontalBar: false, roundStart, roundEnd);
                }
                else
                {
                    var centerX = width / 2;
                    var left = Config.Mirror
                        ? (half == 0 ? centerX - growLength : centerX)
                        : (Config.Growth == SpectrumGrowth.Right ? 0 : width - growLength);
                    SetBar(bar, left, offset, growLength, cellLength, radius, horizontalBar: true, roundStart, roundEnd);
                }
            }
        }

        // Fade toward invisible only after the bars have decayed to zero, and snap back
        // to full opacity the moment a signal returns.
        if (active)
        {
            _barsHost.Opacity = 1.0;
        }
        else if (maxBand <= 0.001f && dtSeconds > 0)
        {
            _barsHost.Opacity = Math.Max(0.0, _barsHost.Opacity - dtSeconds / FadeDuration.TotalSeconds);
        }
    }

    /// <summary>
    /// Places one bar and rounds only its free corners: <paramref name="roundStart"/> is
    /// the left/top end for horizontal/vertical bars, <paramref name="roundEnd"/> the
    /// right/bottom end. A radius of zero (or a bar thinner than twice the radius)
    /// collapses to square corners.
    /// </summary>
    private void SetBar(Border bar, double left, double top, double barWidth, double barHeight, double radius, bool horizontalBar, bool roundStart, bool roundEnd)
    {
        Canvas.SetLeft(bar, left);
        Canvas.SetTop(bar, top);
        bar.Width = Math.Max(0, barWidth);
        bar.Height = Math.Max(0, barHeight);
        var r = Math.Min(radius, Math.Min(barWidth, barHeight) / 2);
        // CornerRadius order: top-left, top-right, bottom-right, bottom-left.
        bar.CornerRadius = horizontalBar
            ? new CornerRadius(roundStart ? r : 0, roundEnd ? r : 0, roundEnd ? r : 0, roundStart ? r : 0)
            : new CornerRadius(roundStart ? r : 0, roundStart ? r : 0, roundEnd ? r : 0, roundEnd ? r : 0);
    }

    private static float MaxBand(ReadOnlySpan<float> bands)
    {
        float max = 0;
        foreach (var value in bands)
        {
            if (value > max)
            {
                max = value;
            }
        }

        return max;
    }
}
