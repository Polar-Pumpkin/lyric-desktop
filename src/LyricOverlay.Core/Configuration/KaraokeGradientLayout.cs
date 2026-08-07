namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Computes the karaoke sweep gradient for a sweep direction and intra-line fraction.
/// "LeftToRight" fills left-to-right, "RightToLeft" fills right-to-left, "CenterOut"
/// expands from the line's center toward both ends, and "FollowAlignment" derives the
/// direction from the element's text alignment.
/// Returns six stops sorted by offset; each marks whether it carries the completed
/// (sung) color or the remaining color. Consecutive stops may share an offset,
/// forming the hard sweep edge between the two colors.
/// </summary>
public static class KaraokeGradientLayout
{
    public const int StopCount = 6;

    public static (double Offset, bool Completed)[] Build(
        KaraokeSweepDirection direction, ElementAlignment alignment, double fraction)
    {
        var f = MathUtils.Clamp(fraction, 0, 1);
        return Resolve(direction, alignment) switch
        {
            KaraokeSweepDirection.LeftToRight => new[]
            {
                (0.0, true), (f, true), (f, false), (1.0, false), (1.0, false), (1.0, false),
            },
            KaraokeSweepDirection.RightToLeft => new[]
            {
                (0.0, false), (1 - f, false), (1 - f, true), (1.0, true), (1.0, true), (1.0, true),
            },
            KaraokeSweepDirection.CenterOut => new[]
            {
                (0.0, true), (f / 2, true), (f / 2, false), (1 - f / 2, false), (1 - f / 2, true), (1.0, true),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null),
        };
    }

    /// <summary>Resolves "follow alignment" to the concrete direction the alignment implies.</summary>
    private static KaraokeSweepDirection Resolve(KaraokeSweepDirection direction, ElementAlignment alignment)
        => direction == KaraokeSweepDirection.FollowAlignment
            ? alignment switch
            {
                ElementAlignment.Left => KaraokeSweepDirection.LeftToRight,
                ElementAlignment.Right => KaraokeSweepDirection.RightToLeft,
                _ => KaraokeSweepDirection.CenterOut,
            }
            : direction;
}
