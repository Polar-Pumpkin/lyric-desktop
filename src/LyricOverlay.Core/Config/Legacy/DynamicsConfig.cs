namespace LyricOverlay.Core.Config.Legacy;

/// <summary>
/// Global audio-reactive dynamics master settings (音频动效主控): one set of parameters for
/// the whole overlay. Elements either follow these (<see cref="DynamicsMode.FollowGlobal"/>),
/// opt out (<see cref="DynamicsMode.Off"/>), or override just the intensity
/// (<see cref="DynamicsMode.Custom"/>) — see <see cref="ElementConfig.DynamicsMode"/>.
/// </summary>
public sealed class DynamicsConfig
{
    /// <summary>Overall dynamics strength applied when <see cref="Enabled"/> is on and no element overrides it.</summary>
    public const double DefaultIntensity = 1.0;

    /// <summary>Lower clamp of <see cref="Intensity"/> (fully still).</summary>
    public const double MinIntensity = 0.0;

    /// <summary>Upper clamp of <see cref="Intensity"/> (and of the per-element custom intensity).</summary>
    public const double MaxIntensity = 2.0;

    /// <summary>Default weight of the level-driven breath channel.</summary>
    public const double DefaultBreathWeight = 0.6;

    /// <summary>Default weight of the beat-driven pulse channel.</summary>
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
