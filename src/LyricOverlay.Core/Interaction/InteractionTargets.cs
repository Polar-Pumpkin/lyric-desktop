using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Interaction;

/// <summary>
/// Which element instances accept mouse input outside edit mode (交互元素). The overlay only
/// polls the cursor for click handling when the displayed layout has at least one of them.
/// </summary>
public static class InteractionTargets
{
    public static bool IsInteractive(Element element) => element.Visible && element.Props switch
    {
        VolumeProps v => v.WheelStep > 0 || v.ClickIconToMute,
        MediaControlsProps m => m.Buttons is { Count: > 0 },
        _ => false,
    };

    public static bool Any(IEnumerable<Element>? elements) => elements is not null && elements.Any(IsInteractive);
}
