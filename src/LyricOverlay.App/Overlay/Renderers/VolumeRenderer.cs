using LyricOverlay.Core.Config;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>System volume bar/ring with icon and percent; hidden when no output device exists.</summary>
public sealed class VolumeRenderer : RatioRenderer
{
    protected override RatioProps DefaultProps() => new VolumeProps();

    public override bool HasContent(FrameContext frame) => frame.Volume is not null;

    protected override double Ratio(FrameContext frame) => frame.Volume is { } v ? VolumeStatus.Ratio(v) : 0;

    protected override string? PartText(PartKind kind, FrameContext frame)
    {
        var state = VolumeStatus.Calculate(frame.Volume ?? new VolumeState(0, false));
        return kind switch
        {
            PartKind.VolumeIcon => state.IconGlyph,
            PartKind.VolumePercent => state.PercentText,
            _ => null,
        };
    }
}
