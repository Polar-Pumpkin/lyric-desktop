using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Layout;

/// <summary>
/// Converts between a <see cref="Frame"/> (9-grid anchor + offset normalized to the canvas)
/// and canvas pixels. The anchor's point on the element (e.g. its bottom-center for
/// <see cref="Anchor.Bottom"/>) sits at the same point on the canvas, shifted by
/// <c>OffsetX * canvasWidth</c> and <c>OffsetY * canvasHeight</c>.
/// </summary>
public static class FrameMath
{
    /// <summary>Horizontal (0, 0.5, 1) and vertical (0, 0.5, 1) fractions of an anchor.</summary>
    public static (double X, double Y) Fractions(Anchor anchor) => anchor switch
    {
        Anchor.TopLeft => (0, 0),
        Anchor.Top => (0.5, 0),
        Anchor.TopRight => (1, 0),
        Anchor.Left => (0, 0.5),
        Anchor.Right => (1, 0.5),
        Anchor.BottomLeft => (0, 1),
        Anchor.Bottom => (0.5, 1),
        Anchor.BottomRight => (1, 1),
        _ => (0.5, 0.5),
    };

    public static Anchor FromFractions(double fx, double fy)
    {
        var col = fx < 0.25 ? 0 : fx > 0.75 ? 2 : 1;
        var row = fy < 0.25 ? 0 : fy > 0.75 ? 2 : 1;
        return (row, col) switch
        {
            (0, 0) => Anchor.TopLeft,
            (0, 1) => Anchor.Top,
            (0, 2) => Anchor.TopRight,
            (1, 0) => Anchor.Left,
            (1, 2) => Anchor.Right,
            (2, 0) => Anchor.BottomLeft,
            (2, 1) => Anchor.Bottom,
            (2, 2) => Anchor.BottomRight,
            _ => Anchor.Center,
        };
    }

    /// <summary>Top-left canvas position of an element of the given rendered size.</summary>
    public static (double Left, double Top) TopLeft(Frame frame, double width, double height, double canvasWidth, double canvasHeight)
    {
        var (fx, fy) = Fractions(frame.Anchor);
        return (
            fx * (canvasWidth - width) + frame.OffsetX * canvasWidth,
            fy * (canvasHeight - height) + frame.OffsetY * canvasHeight);
    }

    /// <summary>Sets the offsets so the element lands at <paramref name="left"/>/<paramref name="top"/>, keeping the anchor.</summary>
    public static void SetTopLeft(Frame frame, double left, double top, double width, double height, double canvasWidth, double canvasHeight)
    {
        var (fx, fy) = Fractions(frame.Anchor);
        frame.OffsetX = canvasWidth > 0 ? (left - fx * (canvasWidth - width)) / canvasWidth : 0;
        frame.OffsetY = canvasHeight > 0 ? (top - fy * (canvasHeight - height)) / canvasHeight : 0;
    }

    /// <summary>The 9-grid anchor nearest to the element's center (canvas split into thirds).</summary>
    public static Anchor NearestAnchor(double left, double top, double width, double height, double canvasWidth, double canvasHeight)
    {
        if (canvasWidth <= 0 || canvasHeight <= 0)
        {
            return Anchor.Center;
        }

        static double Third(double v) => v < 1.0 / 3 ? 0 : v > 2.0 / 3 ? 1 : 0.5;
        return FromFractions(
            Third((left + width / 2) / canvasWidth),
            Third((top + height / 2) / canvasHeight));
    }

    /// <summary>Re-anchors to the nearest grid point, preserving the on-screen position.</summary>
    public static void Reanchor(Frame frame, double width, double height, double canvasWidth, double canvasHeight)
    {
        var (left, top) = TopLeft(frame, width, height, canvasWidth, canvasHeight);
        frame.Anchor = NearestAnchor(left, top, width, height, canvasWidth, canvasHeight);
        SetTopLeft(frame, left, top, width, height, canvasWidth, canvasHeight);
    }
}
