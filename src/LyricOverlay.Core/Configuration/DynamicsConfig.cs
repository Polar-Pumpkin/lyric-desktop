namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Global "dynamics" master settings (动态): one set of audio-reactive parameters for the
/// whole overlay. Elements either follow these (<see cref="DynamicsMode.FollowGlobal"/>),
/// opt out (<see cref="DynamicsMode.Off"/>), or override just the intensity
/// (<see cref="DynamicsMode.Custom"/>) — see <see cref="ElementConfig.DynamicsMode"/>.
/// </summary>
public sealed class DynamicsConfig
{
    public const double DefaultIntensity = 1.0;
    public const double MinIntensity = 0.0;
    public const double MaxIntensity = 2.0;

    public const double DefaultBreathWeight = 0.6;
    public const double DefaultPulseWeight = 1.0;

    /// <summary>Master switch; off settles every element at its rest pose.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Overall dynamics strength multiplier (0..2); 1 is the tuned default look.</summary>
    public double Intensity { get; set; } = DefaultIntensity;

    /// <summary>Weight of the level-driven breath channel (0..1).</summary>
    public double BreathWeight { get; set; } = DefaultBreathWeight;

    /// <summary>Weight of the beat-driven pulse channel (0..1).</summary>
    public double PulseWeight { get; set; } = DefaultPulseWeight;
}
