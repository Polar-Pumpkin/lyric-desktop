using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Editor;

/// <summary>An element's id with its on-screen rectangle (canvas DIPs), listed bottom to top.</summary>
public readonly record struct HitTarget(string Id, LayoutRect Bounds);

/// <summary>
/// Pointer hit testing for the canvas editor, kept free of UI types so it can be unit-tested:
/// which resize handle sits under the pointer, which element is on top, which elements a
/// marquee covers.
/// </summary>
public static class EditorHitTest
{
    /// <summary>Distance from a handle's center that still grabs it.</summary>
    public const double HandleGrabRadius = 8;

    /// <summary>Pointer travel before a press on empty canvas becomes a marquee instead of a click.</summary>
    public const double MarqueeThreshold = 4;

    /// <summary>The eight handle centers of <paramref name="box"/> in <see cref="ResizePolicy.All"/> order.</summary>
    public static IReadOnlyList<(ResizeHandle Handle, double X, double Y)> HandlePoints(LayoutRect box) => new[]
    {
        (ResizeHandle.TopLeft, box.Left, box.Top),
        (ResizeHandle.Top, box.CenterX, box.Top),
        (ResizeHandle.TopRight, box.Right, box.Top),
        (ResizeHandle.Right, box.Right, box.CenterY),
        (ResizeHandle.BottomRight, box.Right, box.Bottom),
        (ResizeHandle.Bottom, box.CenterX, box.Bottom),
        (ResizeHandle.BottomLeft, box.Left, box.Bottom),
        (ResizeHandle.Left, box.Left, box.CenterY),
    };

    /// <summary>
    /// The allowed handle nearest to (<paramref name="x"/>, <paramref name="y"/>) within
    /// <paramref name="radius"/>, or <see cref="ResizeHandle.None"/>. Nearest wins so that on a
    /// small box the corner under the pointer beats the edge handle next to it.
    /// </summary>
    public static ResizeHandle HandleAt(LayoutRect box, double x, double y, double radius, Func<ResizeHandle, bool> allowed)
    {
        var best = ResizeHandle.None;
        var bestDistance = radius * radius;
        foreach (var (handle, hx, hy) in HandlePoints(box))
        {
            if (!allowed(handle))
            {
                continue;
            }

            var distance = (x - hx) * (x - hx) + (y - hy) * (y - hy);
            if (distance <= bestDistance)
            {
                best = handle;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>The topmost target containing the point (later entries draw above earlier ones).</summary>
    public static string? ElementAt(IReadOnlyList<HitTarget> targets, double x, double y)
    {
        for (var i = targets.Count - 1; i >= 0; i--)
        {
            if (targets[i].Bounds.Contains(x, y))
            {
                return targets[i].Id;
            }
        }

        return null;
    }

    /// <summary>Ids of the targets that overlap the marquee, bottom to top.</summary>
    public static IReadOnlyList<string> InMarquee(IReadOnlyList<HitTarget> targets, LayoutRect marquee) =>
        targets.Where(t => Intersects(t.Bounds, marquee)).Select(t => t.Id).ToList();

    /// <summary>The rectangle spanned by two corner points, whichever way they were dragged.</summary>
    public static LayoutRect Span(double x1, double y1, double x2, double y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    /// <summary>The smallest rectangle covering every input.</summary>
    public static LayoutRect Union(IEnumerable<LayoutRect> rects)
    {
        var any = false;
        double left = 0, top = 0, right = 0, bottom = 0;
        foreach (var r in rects)
        {
            if (!any)
            {
                (left, top, right, bottom) = (r.Left, r.Top, r.Right, r.Bottom);
                any = true;
                continue;
            }

            left = Math.Min(left, r.Left);
            top = Math.Min(top, r.Top);
            right = Math.Max(right, r.Right);
            bottom = Math.Max(bottom, r.Bottom);
        }

        return any ? new LayoutRect(left, top, right - left, bottom - top) : new LayoutRect(0, 0, 0, 0);
    }

    private static bool Intersects(LayoutRect a, LayoutRect b) =>
        a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
}
