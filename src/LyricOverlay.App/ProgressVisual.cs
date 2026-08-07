using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.App;

/// <summary>
/// Playback progress element: "3:42 / 4:05" time text plus an optional thin rounded progress
/// bar whose fill is a same-hue gradient of the element's font color. Both are updated per
/// frame from the extrapolated playback position, so the ratio corrects immediately after a
/// seek and freezes on pause.
/// </summary>
public sealed class ProgressVisual : OverlayVisual
{
    private const double BarHeight = 4;
    private const double TrackAlpha = 0.18;
    private const double FillStartAlpha = 0.45;
    private const double MinBarWidth = 20;

    private readonly TextBlock _timeText;
    private readonly Border _barTrack;
    private readonly Border _barFill;

    public ProgressVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        _timeText = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _barFill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(BarHeight / 2),
        };
        _barTrack = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Height = BarHeight,
            CornerRadius = new CornerRadius(BarHeight / 2),
            Child = _barFill,
        };
        var stack = new StackPanel();
        stack.Children.Add(_timeText);
        stack.Children.Add(_barTrack);
        AttachContent(stack);
    }

    public override string DisplayName => $"进度（{Config.Id}）";

    public override bool HasContent => true;

    /// <summary>Frame hook: refreshes the time text and the bar fill ratio.</summary>
    public void UpdateFrame(double positionSeconds, double durationSeconds)
    {
        _timeText.Text = ProgressTime.FormatTrackTime(positionSeconds, durationSeconds);
        if (_barTrack.Visibility == Visibility.Visible)
        {
            _barFill.Width = ProgressTime.Ratio(positionSeconds, durationSeconds) * _barTrack.Width;
        }
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var family = BuildFontFamily(Config);
        var color = ((SolidColorBrush)ParseColor(Config.FontColor)).Color;

        _timeText.FontFamily = family;
        _timeText.FontWeight = BuildFontWeight(Config);
        _timeText.FontStyle = BuildFontStyle(Config);
        _timeText.FontSize = Config.FontSize;
        _timeText.Foreground = ParseColor(Config.FontColor);

        var width = Math.Max(Config.BarWidth, MinBarWidth);
        _barTrack.Width = width;
        _barTrack.Background = new SolidColorBrush(Color.FromArgb((byte)(TrackAlpha * 255), color.R, color.G, color.B));
        _barFill.Background = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb((byte)(FillStartAlpha * 255), color.R, color.G, color.B), 0),
                new GradientStop(color, 1),
            },
            new Point(0, 0),
            new Point(1, 0));
        _barTrack.Visibility = Config.ShowProgressBar ? Visibility.Visible : Visibility.Collapsed;
    }
}
