using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.App;

/// <summary>
/// Playback progress element: up to four time pieces (elapsed, remaining, total, percent)
/// placed at configurable anchors around a progress display. The bar/ring drawing comes from
/// <see cref="RatioDisplayVisualBase{TConfig}"/>; the text rows come from the pure
/// <see cref="ProgressLayout"/> planner; this class only draws. Everything updates per frame
/// from the extrapolated playback position, so the ratio corrects immediately after a seek
/// and freezes on pause.
/// </summary>
public sealed class ProgressVisual : RatioDisplayVisualBase<ProgressConfig>
{
    public ProgressVisual(ProgressConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
    }

    public override string DisplayName => DisplayNameOf("进度", Config);

    public override bool HasContent => true;

    /// <summary>Frame hook: refreshes the piece rows and the progress fill ratio.</summary>
    public void UpdateFrame(double positionSeconds, double durationSeconds)
    {
        var plan = ProgressLayout.Plan(Config, positionSeconds, durationSeconds);
        var ratio = ProgressTime.Ratio(positionSeconds, durationSeconds);

        if (Config.Style == RatioDisplayStyle.Ring)
        {
            SetRow(RingTopText, plan.TopRow);
            SetRow(RingBottomText, plan.BottomRow);
            SetRow(RingLeftText, plan.LeftRow);
            SetRow(RingRightText, plan.RightRow);
            SetRow(RingCenterText, plan.CenterRow);
            RingFill.Data = BuildRingArc(ratio, Config.RingDiameter, Config.RingThickness);
        }
        else
        {
            SetRow(BarTopText, plan.PlainTextRow ?? plan.TopRow);
            SetRow(BarBottomText, plan.BottomRow);
            SetRow(BarLeftText, plan.LeftRow);
            SetRow(BarRightText, plan.RightRow);
            BarTrack.Visibility = plan.IsPlainText ? Visibility.Collapsed : Visibility.Visible;
            UpdateBarFillWidth(ratio);
        }
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        ApplyRatioDisplayConfig();
    }
}
