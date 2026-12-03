using System.Windows;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>
/// System volume bar/ring with icon and percent; hidden when no output device exists. An 交互元素:
/// the wheel adjusts the level and the icon toggles mute (input handled by the overlay controller).
/// </summary>
public sealed class VolumeRenderer : RatioRenderer, IInteractiveRenderer
{
    private const double HoverScale = 1.06;
    private const double ActionScale = 1.18;
    private const double PressedScale = 0.9;

    private bool _clickToMute = true;

    public override void Apply(Element element, RenderStyle style)
    {
        base.Apply(element, style);
        _clickToMute = (element.Props as VolumeProps)?.ClickIconToMute ?? true;
        SetIconScale(1);
    }

    public bool HitAction(Point pointInView) => _clickToMute && IconContains(pointInView);

    public void SetPointer(bool hovered, bool overAction, bool pressed)
        => SetIconScale(pressed ? PressedScale : overAction ? ActionScale : hovered ? HoverScale : 1);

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

    protected override string? WidestPartText(PartKind kind, FrameContext frame)
        => kind == PartKind.VolumePercent ? "100%" : PartText(kind, frame);
}
