using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Lyrics;

/// <summary>
/// A karaoke sweep gradient in absolute element coordinates. <see cref="StartX"/>..<see cref="EndX"/>
/// spans the rendered text ink (not the element box), so the fill edge tracks the glyphs
/// for any alignment. Stops are sorted by offset; equal adjacent offsets form the hard edge.
/// </summary>
public readonly record struct SweepGradient(double StartX, double EndX, IReadOnlyList<(double Offset, bool Completed)> Stops);

/// <summary>
/// Computes the karaoke fill gradient. <see cref="SweepDirection.Auto"/> always fills left to
/// right: reading order does not change with alignment, and deriving the direction from a
/// centered alignment used to fill from both edges at once. <see cref="SweepDirection.CenterOut"/>
/// only applies when chosen explicitly and grows from the middle toward both ends.
/// </summary>
public static class KaraokeSweep
{
    public static SweepDirection Resolve(SweepDirection direction)
        => direction == SweepDirection.Auto ? SweepDirection.LeftToRight : direction;

    /// <summary>Gradient stops over the ink span (0 = ink start, 1 = ink end) for a line progress fraction.</summary>
    public static (double Offset, bool Completed)[] Stops(SweepDirection direction, double fraction)
    {
        var f = MathUtils.Clamp(double.IsNaN(fraction) ? 0 : fraction, 0, 1);
        return Resolve(direction) switch
        {
            SweepDirection.RightToLeft => new[]
            {
                (0.0, false), (1 - f, false), (1 - f, true), (1.0, true),
            },
            SweepDirection.CenterOut => new[]
            {
                (0.0, false), (0.5 - f / 2, false), (0.5 - f / 2, true),
                (0.5 + f / 2, true), (0.5 + f / 2, false), (1.0, false),
            },
            _ => new[]
            {
                (0.0, true), (f, true), (f, false), (1.0, false),
            },
        };
    }

    /// <summary>
    /// Full gradient for text of <paramref name="inkWidth"/> laid out in a box of
    /// <paramref name="boxWidth"/> with the given alignment. Ink wider than the box is
    /// clamped to the box (the text is trimmed/wrapped there).
    /// </summary>
    public static SweepGradient Build(SweepDirection direction, double fraction, double boxWidth, double inkWidth, TextAlign align)
    {
        var box = Math.Max(0, boxWidth);
        var ink = MathUtils.Clamp(inkWidth, 0, box);
        var start = align switch
        {
            TextAlign.Left => 0,
            TextAlign.Right => box - ink,
            _ => (box - ink) / 2,
        };
        return new SweepGradient(start, start + ink, Stops(direction, fraction));
    }

    /// <summary>Width of the completed region in ink units (0..1); equals the fraction for every direction.</summary>
    public static double CompletedWidth(IReadOnlyList<(double Offset, bool Completed)> stops)
    {
        var total = 0.0;
        for (var i = 1; i < stops.Count; i++)
        {
            if (stops[i - 1].Completed && stops[i].Completed)
            {
                total += stops[i].Offset - stops[i - 1].Offset;
            }
        }

        return total;
    }
}
