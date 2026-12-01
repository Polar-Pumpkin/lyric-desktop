namespace LyricOverlay.Core.Layout;

/// <summary>Axis-aligned rectangle in canvas DIPs.</summary>
public readonly record struct LayoutRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
    public double CenterX => Left + Width / 2;
    public double CenterY => Top + Height / 2;

    public bool Contains(double x, double y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>Result of snapping one axis: the shift to apply and the guide line to draw (null = no snap).</summary>
public readonly record struct SnapResult(double Delta, double? GuideLine);

/// <summary>Result of snapping a dragged rectangle on both axes.</summary>
public readonly record struct SnapOutcome(double DeltaX, double DeltaY, double? GuideX, double? GuideY);

/// <summary>
/// Drag snapping: an element's edges and center snap to the canvas edges/center and to the
/// edges/centers of other elements when within a threshold.
/// </summary>
public static class Snapping
{
    /// <summary>Default snap distance in DIPs.</summary>
    public const double DefaultThreshold = 8;

    /// <summary>
    /// Finds the closest (own point, candidate) pair closer than <paramref name="threshold"/>.
    /// The delta moves the own point onto the candidate; the guide is the candidate.
    /// </summary>
    public static SnapResult Snap(IReadOnlyList<double> ownPoints, IReadOnlyList<double> candidates, double threshold)
    {
        var bestDistance = threshold;
        SnapResult best = default;
        foreach (var own in ownPoints)
        {
            foreach (var candidate in candidates)
            {
                var distance = Math.Abs(candidate - own);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = new SnapResult(candidate - own, candidate);
                }
            }
        }

        return best;
    }

    /// <summary>Snaps <paramref name="moving"/> against the canvas and the <paramref name="others"/>' rectangles.</summary>
    public static SnapOutcome SnapRect(
        LayoutRect moving, double canvasWidth, double canvasHeight, IEnumerable<LayoutRect> others, double threshold = DefaultThreshold)
    {
        var xs = new List<double> { 0, canvasWidth / 2, canvasWidth };
        var ys = new List<double> { 0, canvasHeight / 2, canvasHeight };
        foreach (var r in others)
        {
            if (r.Width > 0)
            {
                xs.Add(r.Left);
                xs.Add(r.CenterX);
                xs.Add(r.Right);
            }

            if (r.Height > 0)
            {
                ys.Add(r.Top);
                ys.Add(r.CenterY);
                ys.Add(r.Bottom);
            }
        }

        var x = Snap(new[] { moving.Left, moving.CenterX, moving.Right }, xs, threshold);
        var y = Snap(new[] { moving.Top, moving.CenterY, moving.Bottom }, ys, threshold);
        return new SnapOutcome(x.Delta, y.Delta, x.GuideLine, y.GuideLine);
    }
}
