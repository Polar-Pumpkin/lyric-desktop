namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Computes the karaoke sweep gradient for an alignment and intra-line fraction.
/// The sweep line follows the text alignment: "Left" fills left-to-right, "Right"
/// fills right-to-left, "Center" expands from the line's center toward both ends.
/// Returns six stops sorted by offset; each marks whether it carries the completed
/// (sung) color or the remaining color. Consecutive stops may share an offset,
/// forming the hard sweep edge between the two colors.
/// </summary>
public static class KaraokeGradientLayout
{
    public const int StopCount = 6;

    public static (double Offset, bool Completed)[] Build(ElementAlignment alignment, double fraction)
    {
        var f = MathUtils.Clamp(fraction, 0, 1);
        return alignment switch
        {
            ElementAlignment.Left => new[]
            {
                (0.0, true), (f, true), (f, false), (1.0, false), (1.0, false), (1.0, false),
            },
            ElementAlignment.Right => new[]
            {
                (0.0, false), (1 - f, false), (1 - f, true), (1.0, true), (1.0, true), (1.0, true),
            },
            ElementAlignment.Center => new[]
            {
                (0.0, true), (f / 2, true), (f / 2, false), (1 - f / 2, false), (1 - f / 2, true), (1.0, true),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, null),
        };
    }
}
