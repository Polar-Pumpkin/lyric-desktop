namespace LyricOverlay.Core.Spectrum;

/// <summary>
/// Aggregates an FFT magnitude frame into display bands: the audible range 20 Hz–16 kHz
/// is split logarithmically (like hearing), each band reporting the peak bin magnitude
/// inside it. Sensitivity is applied as a dB shift before the 0..1 clamp, so it behaves
/// like an input gain knob. Band count is the instance's bar count, so mapping runs
/// per instance on the UI thread off the shared frame.
/// </summary>
public static class SpectrumBandMapper
{
    public const float MinFrequency = 20f;
    public const float MaxFrequency = 16000f;

    /// <summary>Converts a linear sensitivity gain (e.g. 2.0) to its dB shift (e.g. +6 dB).</summary>
    public static float SensitivityToDbShift(double sensitivity)
        => 20f * (float)Math.Log10(Math.Max(sensitivity, 1e-6));

    /// <summary>
    /// Maps the frame to <paramref name="bandCount"/> values in [0, 1], one per
    /// logarithmically spaced band. Empty frames produce all zeros.
    /// </summary>
    public static float[] Map(SpectrumFrame frame, int bandCount, float gainDb = 0f)
    {
        var bands = new float[bandCount];
        Map(frame, bandCount, gainDb, bands);
        return bands;
    }

    /// <summary>
    /// Allocation-free variant writing into <paramref name="destination"/> (length must
    /// equal <paramref name="bandCount"/>); the per-frame render path uses it to avoid a
    /// fresh array per instance per frame.
    /// </summary>
    public static void Map(SpectrumFrame frame, int bandCount, float gainDb, Span<float> destination)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bandCount);
        ArgumentOutOfRangeException.ThrowIfNotEqual(destination.Length, bandCount);

        var bins = frame.Magnitudes;
        destination.Clear();
        if (bins.Length < 2)
        {
            return;
        }

        var binHz = (float)frame.SampleRate / (bins.Length * 2);
        var maxBin = bins.Length - 1;
        var logMin = MathF.Log(MinFrequency);
        var logMax = MathF.Log(Math.Min(MaxFrequency, frame.SampleRate / 2f));
        if (logMax <= logMin)
        {
            logMax = logMin + 1f;
        }

        for (var band = 0; band < bandCount; band++)
        {
            var fLow = MathF.Exp(logMin + (logMax - logMin) * band / bandCount);
            var fHigh = MathF.Exp(logMin + (logMax - logMin) * (band + 1) / bandCount);
            // Bin 0 is DC; the display never wants it.
            var low = Math.Clamp((int)(fLow / binHz), 1, maxBin);
            var high = Math.Clamp((int)MathF.Ceiling(fHigh / binHz), low + 1, maxBin + 1);

            float peak = 0f;
            for (var bin = low; bin < high; bin++)
            {
                if (bins[bin] > peak)
                {
                    peak = bins[bin];
                }
            }

            destination[band] = Math.Clamp(peak + gainDb / -SpectrumAnalyzer.DbFloor, 0f, 1f);
        }
    }
}
