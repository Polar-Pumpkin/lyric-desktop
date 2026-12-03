using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Visibility;

/// <summary>What the smart-visibility rules look at, sampled once per frame.</summary>
/// <param name="ForegroundProcess">Foreground executable name (with or without <c>.exe</c>), or null when unknown.</param>
/// <param name="ForegroundIsFullscreen">The foreground window covers its monitor (desktop and this app excluded).</param>
/// <param name="IsPlaying">The player is playing.</param>
/// <param name="PausedForSeconds">How long playback has been paused (0 while playing).</param>
/// <param name="CursorPos">Cursor in canvas DIPs, or null when the hover rule doesn't need it.</param>
/// <param name="ElementBounds">Canvas rectangle per element; empty rectangles never count as hovered.</param>
/// <param name="ClickableIndex">Element that is clickable under the cursor right now (交互元素); it is never hover-dimmed. -1 for none.</param>
public sealed record VisibilitySnapshot(
    string? ForegroundProcess,
    bool ForegroundIsFullscreen,
    bool IsPlaying,
    double PausedForSeconds,
    (double X, double Y)? CursorPos,
    IReadOnlyList<LayoutRect> ElementBounds,
    int ClickableIndex = -1);

/// <summary>Target state the render layer fades towards.</summary>
/// <param name="LayoutId">Layout a rule wants shown instead of the active one, or null.</param>
/// <param name="GlobalOpacity">Opacity of the whole overlay, 0..1.</param>
/// <param name="PerElementOpacity">Extra factor per element (same order as the snapshot's bounds), 0..1.</param>
public sealed record VisibilityDecision(string? LayoutId, double GlobalOpacity, IReadOnlyList<double> PerElementOpacity)
{
    /// <summary>Everything fully shown, no layout override (also what edit mode uses).</summary>
    public static VisibilityDecision Shown(int elementCount)
        => new(null, 1, Enumerable.Repeat(1.0, elementCount).ToArray());
}

/// <summary>
/// 智能显隐 rules, highest priority first: process list, fullscreen, fade when paused, hover dim.
/// A rule that sets the overall opacity (hide or dim) shadows every lower rule that would also set it;
/// a layout switch only picks the layout, so lower opacity rules still apply. Hover dim is per element
/// and never touches click-through.
/// </summary>
public static class VisibilityEngine
{
    /// <summary>Opacity of the process-list 变淡 action.</summary>
    public const double ProcessDimOpacity = 0.3;

    /// <summary>Margin around an element that already counts as hovering it, in DIPs.</summary>
    public const double HoverMargin = 12;

    public static VisibilityDecision Evaluate(VisibilityRules rules, VisibilitySnapshot snapshot)
    {
        string? layoutId = null;
        double? global = null;

        // 1. Process list: the first rule naming the foreground process decides, fullscreen is skipped.
        var processRule = MatchProcess(rules.Processes, snapshot.ForegroundProcess);
        if (processRule is not null)
        {
            switch (processRule.Action)
            {
                case ProcessAction.Hide:
                    global = 0;
                    break;
                case ProcessAction.Dim:
                    global = ProcessDimOpacity;
                    break;
                case ProcessAction.SwitchLayout:
                    layoutId = processRule.LayoutId;
                    break;
            }
        }

        // 2. Fullscreen foreground window.
        else if (snapshot.ForegroundIsFullscreen)
        {
            switch (rules.Fullscreen)
            {
                case FullscreenAction.Hide:
                    global = 0;
                    break;
                case FullscreenAction.SwitchLayout when !string.IsNullOrWhiteSpace(rules.FullscreenLayoutId):
                    layoutId = rules.FullscreenLayoutId;
                    break;
            }
        }

        // 3. Fade out after being paused for a while; reappears as soon as playback resumes.
        if (global is null
            && rules.FadeWhenPaused
            && !snapshot.IsPlaying
            && snapshot.PausedForSeconds >= Math.Max(0, rules.PausedFadeDelaySeconds))
        {
            global = 0;
        }

        var count = snapshot.ElementBounds.Count;
        var perElement = new double[count];
        Array.Fill(perElement, 1.0);

        // 4. Hover dim, per element. Pointless (and skipped) when the overlay is hidden anyway.
        if (rules.HoverDim && global is not 0 && snapshot.CursorPos is { } cursor)
        {
            var hover = Math.Clamp(rules.HoverOpacity, 0, 1);
            for (var i = 0; i < count; i++)
            {
                if (i != snapshot.ClickableIndex && IsHovered(snapshot.ElementBounds[i], cursor))
                {
                    perElement[i] = hover;
                }
            }
        }

        return new VisibilityDecision(layoutId, global ?? 1, perElement);
    }

    /// <summary>Whether <paramref name="cursor"/> is within <paramref name="bounds"/> grown by <see cref="HoverMargin"/>.</summary>
    public static bool IsHovered(LayoutRect bounds, (double X, double Y) cursor)
        => bounds.Width > 0
           && bounds.Height > 0
           && cursor.X >= bounds.Left - HoverMargin
           && cursor.X <= bounds.Right + HoverMargin
           && cursor.Y >= bounds.Top - HoverMargin
           && cursor.Y <= bounds.Bottom + HoverMargin;

    /// <summary>
    /// First rule whose process name matches, ignoring case and a trailing <c>.exe</c> on either side.
    /// A layout-switch rule without a layout id is incomplete and skipped.
    /// </summary>
    public static ProcessRule? MatchProcess(IEnumerable<ProcessRule> rules, string? process)
    {
        if (string.IsNullOrWhiteSpace(process))
        {
            return null;
        }

        var name = StripExe(process);
        foreach (var rule in rules)
        {
            if (rule.Action == ProcessAction.SwitchLayout && string.IsNullOrWhiteSpace(rule.LayoutId))
            {
                continue;
            }

            if (string.Equals(StripExe(rule.ProcessName), name, StringComparison.OrdinalIgnoreCase))
            {
                return rule;
            }
        }

        return null;
    }

    private static string StripExe(string name)
    {
        var trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? trimmed[..^4] : trimmed;
    }
}
