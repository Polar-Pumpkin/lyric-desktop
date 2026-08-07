namespace LyricOverlay.Core.Playback;

/// <summary>Pure helpers for rendering playback time text and progress ratios.</summary>
public static class ProgressTime
{
    /// <summary>
    /// Formats a position in seconds as "m:ss" (minutes may exceed 59), rounded to the
    /// nearest second and clamped to zero; e.g. 225.6 -&gt; "3:46", 3680.2 -&gt; "61:20".
    /// </summary>
    public static string FormatSeconds(double seconds)
    {
        var total = (int)Math.Round(Math.Max(0, seconds));
        return $"{total / 60}:{total % 60:00}";
    }

    /// <summary>
    /// Formats "position / total" for the progress element, e.g. "3:42 / 4:05".
    /// An unknown or non-positive total renders as "--:--".
    /// </summary>
    public static string FormatTrackTime(double positionSeconds, double durationSeconds)
        => $"{FormatSeconds(positionSeconds)} / {FormatTotalTime(durationSeconds)}";

    /// <summary>Formats the total duration, e.g. "4:05"; an unknown or non-positive
    /// total renders as "--:--".</summary>
    public static string FormatTotalTime(double durationSeconds)
        => durationSeconds > 0 ? FormatSeconds(durationSeconds) : "--:--";

    /// <summary>Progress bar ratio in [0, 1]; 0 when the total duration is unknown.</summary>
    public static double Ratio(double positionSeconds, double durationSeconds)
        => durationSeconds <= 0
            ? 0
            : Math.Clamp(positionSeconds / durationSeconds, 0, 1);

    /// <summary>
    /// Formats the remaining time with a minus sign, e.g. 23 seconds left as "-0:23".
    /// An unknown or non-positive total renders as "--:--"; running past the end clamps
    /// to "-0:00".
    /// </summary>
    public static string FormatRemaining(double positionSeconds, double durationSeconds)
        => durationSeconds <= 0
            ? "--:--"
            : $"-{FormatSeconds(durationSeconds - positionSeconds)}";

    /// <summary>
    /// Formats the played share as a whole percent, e.g. "87%". An unknown total renders
    /// as "--%"; the ratio clamps to 100%.
    /// </summary>
    public static string FormatPercent(double positionSeconds, double durationSeconds)
        => durationSeconds <= 0
            ? "--%"
            : $"{Math.Round(Ratio(positionSeconds, durationSeconds) * 100)}%";
}
