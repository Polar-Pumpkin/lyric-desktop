namespace LyricOverlay.Core.Audio;

/// <summary>
/// Immutable per-frame audio features shared by every dynamics-reactive element: a
/// full-band level, the bass-band energy and whether this frame is a bass onset
/// ("beat"). Produced by <see cref="AudioFeaturesExtractor"/> from the shared spectrum
/// pipeline (ADR 0002) — there is no second capture.
/// </summary>
public sealed class AudioFeatures
{
    /// <summary>Rest state used whenever no live features exist (no demand, edit mode).</summary>
    public static AudioFeatures Idle { get; } = new(0f, 0f, beat: false, timestampMs: 0, isActive: false);

    public AudioFeatures(float level, float bass, bool beat, long timestampMs, bool isActive)
    {
        Level = level;
        Bass = bass;
        Beat = beat;
        TimestampMs = timestampMs;
        IsActive = isActive;
    }

    /// <summary>Full-band mean magnitude in [0, 1] (bins are dB-mapped with a −60 dB floor).</summary>
    public float Level { get; }

    /// <summary>Mean magnitude of the 20–160 Hz bass band in [0, 1].</summary>
    public float Bass { get; }

    /// <summary>Whether this frame fires a bass onset (respecting the refractory window).</summary>
    public bool Beat { get; }

    /// <summary>Timestamp of the analyzed spectrum frame; repeated reads of one frame share it.</summary>
    public long TimestampMs { get; }

    /// <summary>
    /// Whether the pipeline is audible (the spectrum monitor's silence state); false is
    /// what drives the dynamics envelope to settle back to rest on pause/silence.
    /// </summary>
    public bool IsActive { get; }
}
