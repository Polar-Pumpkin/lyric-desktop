namespace LyricOverlay.Core.Lyrics;

/// <summary>
/// Locates the active lyric line for a playback position and the intra-line
/// progress fraction used by karaoke sweeping and scroll interpolation.
/// </summary>
public static class LyricLineLocator
{
    /// <summary>
    /// Returns the active line index and its intra-line progress fraction in [0, 1].
    /// Positions at or before the first line map to (0, 0); a position on the very
    /// last line always reads fraction 1.0 (nothing after it to sweep toward);
    /// positions inside a line interpolate between it and the next line start.
    /// Empty documents map to (-1, 0).
    /// </summary>
    public static (int Index, double Fraction) Locate(double positionSeconds, IReadOnlyList<LyricLine> lines)
    {
        if (lines.Count == 0)
        {
            return (-1, 0);
        }

        if (positionSeconds <= lines[0].TimeSeconds)
        {
            return (0, 0);
        }

        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].TimeSeconds <= positionSeconds)
            {
                if (i >= lines.Count - 1)
                {
                    return (i, 1);
                }

                var duration = lines[i + 1].TimeSeconds - lines[i].TimeSeconds;
                var fraction = duration > 0
                    ? (positionSeconds - lines[i].TimeSeconds) / duration
                    : 1.0;
                return (i, Math.Clamp(fraction, 0, 1));
            }
        }

        return (0, 0);
    }
}
