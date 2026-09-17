namespace LyricOverlay.Core.Presentation;

/// <summary>
/// Deterministic synthetic band values the spectrum element animates through in edit
/// mode, so it stays visible and tunable without live audio. A pure function of time —
/// same inputs, same bands — roughly evoking a ~120 BPM beat with per-band motion.
/// </summary>
public static class SpectrumSampleContent
{
    /// <summary>Period of the synthesized beat thump, in seconds (120 BPM).</summary>
    public const double BeatPeriodSeconds = 0.5;

    /// <summary>Pseudo-music band values in [0, 1] for the given time; band values are bass-tilted.</summary>
    public static float[] Bands(double timeSeconds, int bandCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bandCount);

        var bands = new float[bandCount];
        // The beat drives the whole spectrum, so it is shared across bands.
        var beat = Math.Pow(0.5 + 0.5 * Math.Sin(2 * Math.PI * timeSeconds / BeatPeriodSeconds - Math.PI / 2), 2.5);
        for (var k = 0; k < bandCount; k++)
        {
            var wobble = 0.5 + 0.5 * Math.Sin(2 * Math.PI * timeSeconds * (0.9 + 0.117 * k) / 2.0 + 1.7 * k);
            var shimmer = 0.5 + 0.5 * Math.Sin(2 * Math.PI * timeSeconds * (2.3 + 0.29 * k) + 0.83 * k);
            var tilt = 0.15 + 0.85 * Math.Pow(1.0 - (double)k / bandCount, 0.75);
            var value = tilt * (0.30 + 0.55 * beat) * (0.55 + 0.45 * wobble) * (0.70 + 0.30 * shimmer);
            bands[k] = (float)Math.Clamp(value * 1.15, 0.0, 1.0);
        }

        return bands;
    }
}
