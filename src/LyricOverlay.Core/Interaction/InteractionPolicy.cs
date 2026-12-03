using System.Collections.Generic;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Interaction;

public static class InteractionPolicy
{
    /// <summary>
    /// True when the overlay should drop WS_EX_TRANSPARENT so an interactive element can take the click.
    /// Edit mode manages hit-testing itself; fullscreen hide and the pass-through hotkey always win.
    /// </summary>
    public static bool Decide(
        bool editing,
        bool hiddenForFullscreen,
        bool passThroughHotkeyOn,
        ClickMode mode,
        bool modifierDown,
        bool cursorOverInteractive)
    {
        if (editing || hiddenForFullscreen || passThroughHotkeyOn || !cursorOverInteractive)
        {
            return false;
        }

        return mode switch
        {
            ClickMode.Hover => true,
            ClickMode.Modifier => modifierDown,
            _ => false,
        };
    }
}

public static class InteractionHitTester
{
    /// <summary>Index of the topmost (last) non-empty rect containing the point, or -1.</summary>
    public static int Hit(IReadOnlyList<LayoutRect> bounds, double x, double y)
    {
        for (var i = bounds.Count - 1; i >= 0; i--)
        {
            var r = bounds[i];
            if (r.Width > 0 && r.Height > 0 && x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom)
            {
                return i;
            }
        }

        return -1;
    }
}
