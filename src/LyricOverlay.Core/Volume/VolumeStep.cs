namespace LyricOverlay.Core.Volume;

/// <summary>Writes the default output endpoint (implemented by the CoreAudio provider).</summary>
public interface IVolumeController
{
    void SetLevel(double level);

    void SetMuted(bool muted);
}

public static class VolumeStep
{
    public const int WheelNotch = 120;

    /// <summary>
    /// Applies a mouse-wheel delta (120 per notch) to a 0..1 level. Returns null when the
    /// step is disabled (≤0), the delta is zero, or the level is unknown.
    /// </summary>
    public static double? Apply(double level, int wheelDelta, double step)
    {
        if (step <= 0 || wheelDelta == 0 || double.IsNaN(level))
        {
            return null;
        }

        var next = level + step * wheelDelta / (double)WheelNotch;
        return Math.Round(Math.Clamp(next, 0, 1), 4);
    }
}
