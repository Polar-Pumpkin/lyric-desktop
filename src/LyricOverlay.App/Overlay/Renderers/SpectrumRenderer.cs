using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// Bar spectrum. Geometry comes from <see cref="SpectrumGeometry"/>; a mirrored bar is one
/// rectangle centered on the axis (no seam, rounded at both tips). Bars decay to zero on
/// silence, then the whole canvas fades out; the min-bar floor only applies while audio is
/// active. In edit mode it animates sample content so it can be placed and tuned silently.
/// </summary>
public sealed class SpectrumRenderer : IElementRenderer
{
    private const double FadeSeconds = 0.2;
    private const double SilentBand = 0.001;
    private const double DefaultWidth = 640;
    private const double DefaultHeight = 160;

    private readonly Canvas _host = new() { ClipToBounds = false };
    private readonly List<Border> _bars = new();
    private readonly List<SolidColorBrush> _brushes = new();
    private readonly float[] _bandBuffer = new float[SpectrumProps.MaxBarCount];
    private readonly LayoutRect[] _rects = new LayoutRect[SpectrumProps.MaxBarCount];

    private SpectrumProps _props = new();
    private SpectrumSmoother _smoother = new(1);
    private Color _base = Colors.White;
    private Color _gradient = Colors.White;
    private double _width = DefaultWidth;
    private double _height = DefaultHeight;
    private double _lastApply = double.NegativeInfinity;
    private bool _structureDirty = true;
    private bool _sampleMode;

    public FrameworkElement View => _host;

    public void Apply(Element element, RenderStyle style)
    {
        _props = element.Props as SpectrumProps ?? new SpectrumProps();
        _width = Math.Max(1, element.Frame.Width > 0 ? element.Frame.Width : DefaultWidth);
        _height = Math.Max(1, element.Frame.Height > 0 ? element.Frame.Height : DefaultHeight);
        _host.Width = _width;
        _host.Height = _height;
        _base = style.Color(_props.Color);
        _gradient = style.Color(_props.GradientColor);
        var bandCount = BandCount();
        if (_smoother.Smoothing != _props.Smoothing || BarTotal() != _bars.Count)
        {
            _smoother = new SpectrumSmoother(bandCount, Math.Clamp(_props.Smoothing, 0, 1));
        }

        _structureDirty = true;
    }

    public bool HasContent(FrameContext frame) => frame.Editing || frame.Spectrum is not null;

    public void Tick(FrameContext frame)
    {
        _sampleMode = frame.Editing;
        var fps = Math.Clamp(_props.Fps, 15, 144);
        var interval = 1.0 / fps;
        if (frame.NowSeconds - _lastApply < interval)
        {
            return;
        }

        var dt = double.IsNegativeInfinity(_lastApply) ? 1.0 / 60 : Math.Clamp(frame.NowSeconds - _lastApply, 0, 0.5);
        _lastApply = frame.NowSeconds;

        var bandCount = BandCount();
        if (_structureDirty || _bars.Count != BarTotal())
        {
            Rebuild(bandCount);
        }

        ReadOnlySpan<float> bands;
        bool active;
        if (_sampleMode)
        {
            bands = SpectrumSampleContent.Bands(frame.NowSeconds % 60.0, bandCount);
            active = true;
        }
        else
        {
            if (frame.Spectrum is null)
            {
                _host.Visibility = Visibility.Collapsed;
                return;
            }

            _host.Visibility = Visibility.Visible;
            SpectrumBandMapper.Map(
                frame.Spectrum,
                bandCount,
                SpectrumBandMapper.SensitivityToDbShift(Math.Clamp(_props.Sensitivity, 0.1, 4.0)),
                _bandBuffer.AsSpan(0, bandCount));
            bands = _bandBuffer.AsSpan(0, bandCount);
            active = frame.SpectrumActive;
        }

        Update(_smoother.Apply(bands, dt), active, dt);
    }

    private int BandCount() => Math.Clamp(_props.BarCount, SpectrumProps.MinBarCount, SpectrumProps.MaxBarCount);

    private int BarTotal() => BandCount();

    /// <summary>Recreates the bar pool and per-band brushes (colors and gradient are baked into the brushes).</summary>
    private void Rebuild(int bandCount)
    {
        _host.Children.Clear();
        _bars.Clear();
        _brushes.Clear();
        if (_smoother.Smoothing != _props.Smoothing)
        {
            _smoother.Smoothing = Math.Clamp(_props.Smoothing, 0, 1);
        }

        var from = ToArgb(_base);
        var to = ToArgb(_gradient);
        for (var band = 0; band < bandCount; band++)
        {
            var t = bandCount > 1 ? (double)band / (bandCount - 1) : 0;
            var argb = _props.UseGradient ? SpectrumGeometry.Blend(from, to, t) : from;
            var brush = new SolidColorBrush(Color.FromArgb(_base.A, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            brush.Freeze();
            _brushes.Add(brush);
            var bar = new Border { Background = brush, Visibility = Visibility.Hidden, SnapsToDevicePixels = true };
            _bars.Add(bar);
            _host.Children.Add(bar);
        }

        _structureDirty = false;
    }

    private void Update(float[] bands, bool active, double dt)
    {
        var floor = active ? Math.Clamp(_props.MinBarHeight, 0, 100) : 0;
        var count = SpectrumGeometry.Layout(bands, _width, _height, _props, floor, _rects);
        var maxBand = MaxBand(bands);
        var drawn = active || maxBand > SilentBand || _host.Opacity > 0;
        var radius = Math.Clamp(_props.BarRadius, 0, 100);

        for (var i = 0; i < _bars.Count; i++)
        {
            var bar = _bars[i];
            if (!drawn || i >= count)
            {
                bar.Visibility = Visibility.Hidden;
                continue;
            }

            var r = _rects[i];
            bar.Visibility = Visibility.Visible;
            Canvas.SetLeft(bar, r.Left);
            Canvas.SetTop(bar, r.Top);
            bar.Width = Math.Max(0, r.Width);
            bar.Height = Math.Max(0, r.Height);
            bar.CornerRadius = new CornerRadius(Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        }

        // Fade only after the bars decayed to zero; snap back as soon as a signal returns.
        if (active)
        {
            _host.Opacity = 1;
        }
        else if (maxBand <= SilentBand && dt > 0)
        {
            _host.Opacity = Math.Max(0, _host.Opacity - dt / FadeSeconds);
        }
    }

    private static uint ToArgb(Color c) => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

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
