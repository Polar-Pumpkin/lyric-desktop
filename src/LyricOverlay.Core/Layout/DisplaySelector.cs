using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Layout;

/// <summary>A connected monitor, in DIPs of the virtual screen.</summary>
public sealed record DisplayInfo(string DeviceName, LayoutRect Bounds, LayoutRect WorkArea, bool IsPrimary);

/// <summary>
/// Picks the monitor a layout is shown on. Pure: the caller re-runs it on every display
/// change, so a disconnected <see cref="DisplayMode.ByDeviceName"/> monitor falls back to the
/// primary and the layout returns once the monitor reconnects (the policy never changes).
/// </summary>
public static class DisplaySelector
{
    /// <param name="cursor">Cursor position, used by <see cref="DisplayMode.FollowCursorAtStart"/>.</param>
    public static DisplayInfo? Select(IReadOnlyList<DisplayInfo> displays, DisplayPolicy policy, (double X, double Y)? cursor = null)
    {
        if (displays.Count == 0)
        {
            return null;
        }

        var primary = displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
        return policy.Mode switch
        {
            DisplayMode.ByDeviceName => ByName(displays, policy.DeviceName) ?? primary,
            DisplayMode.FollowCursorAtStart when cursor is { } c
                => displays.FirstOrDefault(d => d.Bounds.Contains(c.X, c.Y)) ?? primary,
            _ => primary,
        };
    }

    private static DisplayInfo? ByName(IReadOnlyList<DisplayInfo> displays, string? name)
        => string.IsNullOrWhiteSpace(name)
            ? null
            : displays.FirstOrDefault(d => string.Equals(d.DeviceName, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Stateful wrapper for the app: resolves <see cref="DisplayMode.FollowCursorAtStart"/> once
/// (the monitor under the cursor at startup is remembered by name, so it also survives a
/// disconnect/reconnect), and reports whether the chosen monitor's geometry changed.
/// </summary>
public sealed class DisplayTracker
{
    private string? _followCursorDevice;

    public DisplayInfo? Current { get; private set; }

    /// <summary>Re-selects the monitor. Returns true when the target or its work area changed.</summary>
    public bool Update(IReadOnlyList<DisplayInfo> displays, DisplayPolicy policy, (double X, double Y)? cursor = null)
    {
        DisplayInfo? next;
        if (policy.Mode == DisplayMode.FollowCursorAtStart)
        {
            if (_followCursorDevice is null)
            {
                _followCursorDevice = DisplaySelector.Select(displays, policy, cursor)?.DeviceName;
            }

            next = DisplaySelector.Select(
                displays, new DisplayPolicy { Mode = DisplayMode.ByDeviceName, DeviceName = _followCursorDevice ?? "" });
        }
        else
        {
            _followCursorDevice = null;
            next = DisplaySelector.Select(displays, policy, cursor);
        }

        var changed = next != Current;
        Current = next;
        return changed;
    }
}

/// <summary>Proportional scaling of design units to a work area.</summary>
public static class LayoutScale
{
    /// <summary>Scale factor from design units to DIPs: work-area height over the layout's design height.</summary>
    public static double For(double workAreaHeight, double designHeight)
        => designHeight > 0 && workAreaHeight > 0 ? workAreaHeight / designHeight : 1;

    /// <summary>
    /// Canvas rectangle of an element. <paramref name="measuredWidth"/>/<paramref name="measuredHeight"/>
    /// are the rendered size in DIPs (already scaled), e.g. from WPF layout for auto-height elements.
    /// </summary>
    public static LayoutRect Place(Frame frame, double measuredWidth, double measuredHeight, double canvasWidth, double canvasHeight)
    {
        var (left, top) = FrameMath.TopLeft(frame, measuredWidth, measuredHeight, canvasWidth, canvasHeight);
        return new LayoutRect(left, top, measuredWidth, measuredHeight);
    }
}
