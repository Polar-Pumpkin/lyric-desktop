using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Audio;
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
/// <para>
/// Audio-reactive: on top of the shared glow/scale channels, a sheen glides back and forth
/// along the bar/ring gradient — its travel speed picks up on beats and its brightness
/// follows the bass energy, so the fill visibly flows with the music (PRD 色彩流动).
/// </para>
/// </summary>
public sealed class ProgressVisual : RatioDisplayVisualBase<ProgressConfig>
{
    /// <summary>Sheen glide speed at silence, in phase radians per second at intensity 1; bass and beats push it along.</summary>
    private const double SheenBaseSpeed = 0.1;

    /// <summary>Extra glide speed per unit of bass energy — the displacement-amplitude channel.</summary>
    private const double SheenBassSpeed = 3.0;

    private const double SheenBeatSpeed = 1.5;

    /// <summary>Bass band mean scaled into the sheen's brightness; typical mixes sit near or above this.</summary>
    private const float SheenBassFullScale = 0.25f;

    private double _sheenPhase;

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

    /// <summary>Audio-reactive extension: the sheen's travel speed follows bass energy (its displacement over time
    /// is proportional to it, per the PRD), beats push it along, and its brightness tracks bass as well.</summary>
    protected override void ApplyDynamics(AudioFeatures features, float breath, float pulse, double intensity, double dtSeconds)
    {
        base.ApplyDynamics(features, breath, pulse, intensity, dtSeconds);
        var speed = intensity * (SheenBaseSpeed + SheenBassSpeed * features.Bass + SheenBeatSpeed * pulse);
        _sheenPhase = (_sheenPhase + dtSeconds * speed) % (2 * Math.PI);
        var position = (Math.Sin(_sheenPhase) + 1.0) / 2.0;
        var strength = Math.Clamp(intensity * Math.Clamp(features.Bass / SheenBassFullScale, 0f, 1f), 0.0, 1.0);
        ApplySheen(position, strength);
    }

    protected override void OnDynamicsRest()
    {
        _sheenPhase = 0;
        ApplySheen(0, 0);
    }
}
