namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>
/// Unit-normalization policy for the YesPlayMusic /player endpoint. Measured with a
/// real curl on 2026-08-06: "progress" is already in seconds (e.g. 9.900156) and
/// "currentTrack.dt" is Netease milliseconds (e.g. 167080 for a 2:47 track).
/// </summary>
public static class PlayerApiScales
{
    /// <summary>Multiplier from the raw position unit reported by /player to seconds.</summary>
    public const double PositionToSecondsScale = 1.0;

    /// <summary>Multiplier from the raw track duration to seconds.</summary>
    public const double DurationToSecondsScale = 0.001;
}
