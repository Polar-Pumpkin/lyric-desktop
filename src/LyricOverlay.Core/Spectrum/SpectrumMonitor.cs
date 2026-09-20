using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Spectrum;

/// <summary>
/// Orchestrates one shared <see cref="ISpectrumSource"/> for every spectrum element and
/// every audio-reactive (dynamics) element: starts capture when demand appears, stops it
/// when demand drops (power first), retries failed starts with a capped exponential
/// backoff (device missing → hidden element, no busy loop), and detects silence so
/// visuals can decay away while the capture keeps running. Demand is the union of the
/// spectrum demand and the features demand — either alone keeps the capture alive. Each
/// captured frame is also distilled into <see cref="AudioFeatures"/> (level, bass, beat)
/// for the dynamics subscribers. Driven once per frame from the existing frame hook —
/// like <see cref="LyricOverlay.Core.Volume.VolumeMonitor"/>, testable with a fake source
/// and clock.
/// </summary>
public sealed class SpectrumMonitor
{
    /// <summary>Silence grace: the pipeline stays "active" this long after the last audible frame.</summary>
    public const long DefaultSilenceMs = 300;

    public const long DefaultRetryBaseMs = 1000;
    public const long DefaultRetryMaxMs = 5000;

    /// <summary>Peak magnitude at or above this counts as audible (bins are 0..1 dB-mapped).</summary>
    public const float SilenceThreshold = 0.02f;

    private readonly ISpectrumSource _source;
    private readonly IClock _clock;
    private readonly AudioFeaturesExtractor _featuresExtractor = new();
    private readonly long _silenceMs;
    private readonly long _retryBaseMs;
    private readonly long _retryMaxMs;
    private long _retryBackoffMs;
    private long? _nextAttemptMs;
    private long? _lastAudibleMs;

    public SpectrumMonitor(
        ISpectrumSource source,
        IClock clock,
        long silenceMs = DefaultSilenceMs,
        long retryBaseMs = DefaultRetryBaseMs,
        long retryMaxMs = DefaultRetryMaxMs)
    {
        _source = source;
        _clock = clock;
        _silenceMs = silenceMs;
        _retryBaseMs = retryBaseMs;
        _retryMaxMs = retryMaxMs;
        _retryBackoffMs = retryBaseMs;
    }

    /// <summary>Whether any spectrum or dynamics element currently wants the capture.</summary>
    public bool Demand { get; private set; }

    /// <summary>
    /// Whether the capture is running and audible within the silence grace; visuals fade
    /// out when false and reappear instantly when true.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>The latest captured frame, or null while no capture is running.</summary>
    public SpectrumFrame? Frame { get; private set; }

    /// <summary>
    /// Audio features distilled from the latest frame (level, bass, beat), or null while
    /// no frame is available. Dynamics subscribers feed this — or idle when null — to
    /// their <see cref="DynamicsEnvelope"/>.
    /// </summary>
    public AudioFeatures? Features { get; private set; }

    /// <summary>Updates demand. Dropping demand stops the capture immediately.</summary>
    public void SetDemand(bool spectrumDemand, bool featuresDemand = false)
    {
        Demand = spectrumDemand || featuresDemand;
        if (Demand)
        {
            return;
        }

        if (_source.IsRunning)
        {
            _source.Stop();
        }

        Frame = null;
        Features = null;
        IsActive = false;
        _retryBackoffMs = _retryBaseMs;
        _nextAttemptMs = null;
        _lastAudibleMs = null;
    }

    /// <summary>Advances the state machine; call once per frame while the overlay is alive.</summary>
    public void Update()
    {
        if (!Demand)
        {
            return;
        }

        if (!_source.IsRunning)
        {
            TryStartWithinBackoff(_clock.MonotonicMs);
            if (!_source.IsRunning)
            {
                Frame = null;
                Features = null;
                IsActive = false;
                return;
            }
        }

        var frame = _source.Latest;
        Frame = frame;
        if (frame is null)
        {
            Features = null;
            IsActive = false;
            return;
        }

        var now = _clock.MonotonicMs;
        if (frame.Peak() >= SilenceThreshold)
        {
            _lastAudibleMs = now;
            IsActive = true;
        }
        else
        {
            IsActive = _lastAudibleMs is not null && now - _lastAudibleMs < _silenceMs;
        }

        Features = _featuresExtractor.Process(frame, IsActive);
    }

    private void TryStartWithinBackoff(long now)
    {
        if (_nextAttemptMs is not null && now < _nextAttemptMs)
        {
            return;
        }

        if (_source.TryStart())
        {
            _retryBackoffMs = _retryBaseMs;
            _nextAttemptMs = null;
        }
        else
        {
            _nextAttemptMs = now + _retryBackoffMs;
            _retryBackoffMs = Math.Min(_retryBackoffMs * 2, _retryMaxMs);
        }
    }
}
