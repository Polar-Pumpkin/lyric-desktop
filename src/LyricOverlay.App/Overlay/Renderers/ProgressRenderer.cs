using LyricOverlay.Core.Config;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>Playback progress bar/ring; the fill sheen follows the bass when dynamics are on.</summary>
public sealed class ProgressRenderer : RatioRenderer
{
    private const double SheenBaseSpeed = 0.1;
    private const double SheenBassSpeed = 3.0;
    private const double SheenBeatSpeed = 1.5;
    private const double SheenBassFullScale = 0.25;

    private double _phase;

    protected override RatioProps DefaultProps() => new ProgressProps();

    public override bool HasContent(FrameContext frame) => frame.HasTrack;

    protected override double Ratio(FrameContext frame) => ProgressTime.Ratio(frame.PositionSeconds, frame.DurationSeconds);

    protected override string? PartText(PartKind kind, FrameContext frame) => kind switch
    {
        PartKind.Elapsed => ProgressTime.FormatSeconds(frame.PositionSeconds),
        PartKind.Remaining => ProgressTime.FormatRemaining(frame.PositionSeconds, frame.DurationSeconds),
        PartKind.Total => ProgressTime.FormatTotalTime(frame.DurationSeconds),
        PartKind.Percent => ProgressTime.FormatPercent(frame.PositionSeconds, frame.DurationSeconds),
        _ => null,
    };

    // Elapsed and remaining never outgrow the total; the percent peaks at "100%".
    protected override string? WidestPartText(PartKind kind, FrameContext frame) => kind switch
    {
        PartKind.Elapsed or PartKind.Total => ProgressTime.FormatTotalTime(frame.DurationSeconds),
        PartKind.Remaining => ProgressTime.FormatRemaining(0, frame.DurationSeconds),
        PartKind.Percent => "100%",
        _ => null,
    };

    public override void ApplyDynamics(FrameContext frame, double intensity)
    {
        if (intensity <= 0)
        {
            SetSheen(0, 0);
            return;
        }

        var bass = frame.Features.Bass;
        var speed = intensity * (SheenBaseSpeed + SheenBassSpeed * bass + SheenBeatSpeed * frame.Pulse);
        _phase = (_phase + frame.DeltaSeconds * speed) % (2 * Math.PI);
        var position = (Math.Sin(_phase) + 1) / 2;
        var strength = Math.Clamp(intensity * Math.Clamp(bass / SheenBassFullScale, 0, 1), 0, 1);
        SetSheen(position, strength);
    }
}
