using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.Core.Audio;

/// <summary>
/// Derives <see cref="AudioFeatures"/> from the shared spectrum pipeline's frames. Level
/// is the mean magnitude over the audible bins (bin 0 is DC and excluded); bass is the
/// mean over the 20–160 Hz band. A beat fires when the bass energy clears an absolute
/// floor and jumps above its short-term running mean, with a refractory window so one
/// hit yields one beat. Frames are keyed by their spectrum timestamp, so repeated reads
/// of the same frame (rendering runs faster than capture) return the cached result
/// instead of re-analyzing.
/// </summary>
public sealed class AudioFeaturesExtractor
{
    /// <summary>A beat requires the bass band to exceed this multiple of its short-term mean.</summary>
    public const float BeatRatio = 1.4f;

    /// <summary>Absolute bass floor for beats; below this even a relative jump is noise.</summary>
    public const float BeatMinBass = 0.04f;

    /// <summary>Minimum spacing between two beats.</summary>
    public const long BeatRefractoryMs = 150;

    /// <summary>Bounds of the bass band the features and the beat detector watch, in Hz.</summary>
    public const float MinFrequency = 20f;
    public const float MaxFrequency = 160f;

    /// <summary>Per-frame blend of the running bass mean (short-term context for onset judging).</summary>
    private const float MeanAlpha = 0.15f;

    private float _bassMean;
    private long _lastFrameTimestampMs = -1;
    private bool _hasBeat;
    private long _lastBeatTimestampMs;
    private AudioFeatures _last = AudioFeatures.Idle;

    public AudioFeatures Process(SpectrumFrame? frame, bool isActive)
    {
        if (frame is null || frame.Magnitudes.Length < 2)
        {
            _lastFrameTimestampMs = -1;
            _last = AudioFeatures.Idle;
            return _last;
        }

        if (frame.TimestampMs == _lastFrameTimestampMs)
        {
            return _last.IsActive == isActive
                ? _last
                : _last = new AudioFeatures(_last.Level, _last.Bass, _last.Beat, _last.TimestampMs, isActive);
        }

        _lastFrameTimestampMs = frame.TimestampMs;

        var bins = frame.Magnitudes;
        double levelSum = 0;
        for (var i = 1; i < bins.Length; i++)
        {
            levelSum += bins[i];
        }

        var level = (float)(levelSum / (bins.Length - 1));

        var binHz = (float)frame.SampleRate / (bins.Length * 2);
        var maxBin = bins.Length - 1;
        var low = Math.Clamp((int)(MinFrequency / binHz), 1, maxBin);
        var high = Math.Clamp((int)MathF.Ceiling(MaxFrequency / binHz), low + 1, maxBin + 1);
        double bassSum = 0;
        for (var i = low; i < high; i++)
        {
            bassSum += bins[i];
        }

        var bass = (float)(bassSum / (high - low));

        // Judge against the pre-hit mean, then fold the current frame into it.
        var refractoryOk = !_hasBeat || frame.TimestampMs - _lastBeatTimestampMs >= BeatRefractoryMs;
        var beat = isActive
            && bass >= BeatMinBass
            && bass > _bassMean * BeatRatio
            && refractoryOk;
        if (beat)
        {
            _hasBeat = true;
            _lastBeatTimestampMs = frame.TimestampMs;
        }

        _bassMean += (bass - _bassMean) * MeanAlpha;

        _last = new AudioFeatures(
            Math.Clamp(level, 0f, 1f),
            Math.Clamp(bass, 0f, 1f),
            beat,
            frame.TimestampMs,
            isActive);
        return _last;
    }
}
