namespace LyricOverlay.Core;

/// <summary>
/// Pure snap math for drag alignment: given the points on the dragged element (its edges
/// and center) and a set of candidate guide lines (screen edges, screen center, other
/// elements' edges and centers), returns the adjustment that snaps the element to the
/// nearest candidate within the threshold, plus the matched guide position for drawing
/// an alignment line.
/// </summary>
public static class SnapMath
{
    /// <summary>Result of a snap attempt: the position delta to apply, and the guide line
    /// coordinate to draw (null when nothing snapped).</summary>
    public readonly record struct SnapResult(double Delta, double? GuideLine);

    /// <summary>
    /// Finds the closest own-point/candidate pair closer than <paramref name="threshold"/>
    /// and returns the delta that moves the whole element so that pair coincides. Returns a
    /// zero delta with no guide when nothing is close enough.
    /// </summary>
    public static SnapResult Snap(
        IReadOnlyList<double> ownPoints,
        IReadOnlyList<double> candidates,
        double threshold)
    {
        var bestDistance = threshold;
        var bestDelta = 0.0;
        double? bestGuide = null;

        foreach (var own in ownPoints)
        {
            foreach (var candidate in candidates)
            {
                var distance = Math.Abs(own - candidate);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestDelta = candidate - own;
                    bestGuide = candidate;
                }
            }
        }

        return new SnapResult(bestDelta, bestGuide);
    }
}
