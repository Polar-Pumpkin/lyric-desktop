using LyricOverlay.Core.Volume;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Pure layout planning for the volume element: places the icon and percent-text pieces into
/// the shared <see cref="RatioDisplayLayout"/> planner with the volume merge rules — same-anchor
/// pieces sit side by side with no separator, and none style merges them into one centered row.
/// The default configuration places the icon at the bar's left end and the percent above.
/// </summary>
public static class VolumeLayout
{
    public static RatioLayoutPlan Plan(VolumeConfig config, VolumeDisplayState display)
    {
        var pieces = new List<(PieceAnchor Anchor, string Text)>();
        if (config.ShowIcon)
        {
            pieces.Add((config.IconAnchor, display.IconGlyph));
        }

        if (config.ShowPercent)
        {
            pieces.Add((config.PercentAnchor, display.PercentText));
        }

        var isRing = config.Style == RatioDisplayStyle.Ring;
        var isPlainText = config.Style == RatioDisplayStyle.None;
        return RatioDisplayLayout.Plan(isPlainText, isRing, pieces, "");
    }
}
