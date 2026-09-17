namespace LyricOverlay.Core.Spectrum;

/// <summary>
/// Per-instance smoothing of band values: rising targets apply immediately (fast attack
/// keeps the visualization on the beat), falling targets decay exponentially with a
/// time-constant driven by the smoothing parameter, normalized by the elapsed time so
/// the feel is frame-rate independent. Smoothing 0 follows instantly in both directions;
/// 0.5 ≈ 0.32 retention per second; 1.0 is the longest tail.
/// </summary>
public sealed class SpectrumSmoother
{
    public const double DefaultSmoothing = 0.5;

    private float[] _values;

    public SpectrumSmoother(int bandCount, double smoothing = DefaultSmoothing)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bandCount);
        _values = new float[bandCount];
        Smoothing = Math.Clamp(smoothing, 0.0, 1.0);
    }

    /// <summary>Smoothing amount in [0, 1]; 0 follows instantly, higher values fall slower. Writable so the editor panel can retune a live element.</summary>
    public double Smoothing { get; set; }

    /// <summary>
    /// Advances toward <paramref name="target"/> over <paramref name="dtSeconds"/> and
    /// returns the internal buffer (length follows the target length).
    /// </summary>
    public float[] Apply(ReadOnlySpan<float> target, double dtSeconds)
    {
        if (_values.Length != target.Length)
        {
            _values = new float[target.Length];
        }

        var retention = Math.Pow(10, -3 * Smoothing);
        var factor = Math.Pow(retention, dtSeconds);
        for (var i = 0; i < _values.Length; i++)
        {
            var goal = Math.Clamp(target[i], 0f, 1f);
            var current = _values[i];
            if (goal >= current || Smoothing <= 0)
            {
                _values[i] = goal;
            }
            else
            {
                _values[i] = (float)(goal + (current - goal) * factor);
            }
        }

        return _values;
    }
}
