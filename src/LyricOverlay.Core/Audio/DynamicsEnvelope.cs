namespace LyricOverlay.Core.Audio;

/// <summary>
/// Shapes raw <see cref="AudioFeatures"/> into the two dynamics channels every reactive
/// element consumes: breath (a slow low-pass of the music level) and pulse (a snappy
/// decay from each beat). While the pipeline is inactive (silence/pause) both channels
/// ease back to zero — the "settle to rest" behavior. Every advance is exponential in
/// dt, so results are frame-rate independent. The global weights multiply the channels;
/// per-element intensity applies where the channels are consumed.
/// </summary>
public sealed class DynamicsEnvelope
{
    /// <summary>Level tracking time constant of the breath channel.</summary>
    public const double BreathTauSeconds = 0.4;

    /// <summary>Decay time constant of the pulse channel after a beat.</summary>
    public const double PulseTauSeconds = 0.15;

    /// <summary>Time constant for easing back to rest when the pipeline goes inactive; ~1 s to visually settle from full scale.</summary>
    public const double RestTauSeconds = 0.25;

    /// <summary>Gain on the raw level before it becomes the breath target, so typical mixes breathe visibly.</summary>
    public const float LevelGain = 2.0f;

    private double _breathWeight;
    private double _pulseWeight;
    private float _breath;
    private float _pulse;

    public DynamicsEnvelope(double breathWeight, double pulseWeight)
    {
        _breathWeight = Math.Clamp(breathWeight, 0.0, 1.0);
        _pulseWeight = Math.Clamp(pulseWeight, 0.0, 1.0);
    }

    /// <summary>Weight of the breath channel; settable so live config edits take effect without rebuilding.</summary>
    public double BreathWeight { get => _breathWeight; set => _breathWeight = Math.Clamp(value, 0.0, 1.0); }

    /// <summary>Weight of the pulse channel; settable so live config edits take effect without rebuilding.</summary>
    public double PulseWeight { get => _pulseWeight; set => _pulseWeight = Math.Clamp(value, 0.0, 1.0); }

    /// <summary>
    /// Advances both channels by <paramref name="dtSeconds"/> and returns the weighted
    /// (breath, pulse) pair. A non-positive dt returns the current state unchanged.
    /// </summary>
    public (float Breath, float Pulse) Update(AudioFeatures features, double dtSeconds)
    {
        if (dtSeconds <= 0)
        {
            return (WeightedBreath, WeightedPulse);
        }

        var breathTau = features.IsActive ? BreathTauSeconds : RestTauSeconds;
        var breathTarget = features.IsActive ? Math.Clamp(features.Level * LevelGain, 0f, 1f) : 0f;
        _breath += (float)((breathTarget - _breath) * (1 - Math.Exp(-dtSeconds / breathTau)));

        if (features.IsActive && features.Beat)
        {
            _pulse = 1f;
        }
        else
        {
            var pulseTau = features.IsActive ? PulseTauSeconds : RestTauSeconds;
            _pulse *= (float)Math.Exp(-dtSeconds / pulseTau);
        }

        if (_pulse < 0.001f)
        {
            _pulse = 0f;
        }

        return (WeightedBreath, WeightedPulse);
    }

    private float WeightedBreath => (float)(_breath * _breathWeight);
    private float WeightedPulse => (float)(_pulse * _pulseWeight);
}
