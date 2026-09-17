namespace LyricOverlay.Core.Spectrum;

/// <summary>
/// Immutable snapshot of the loopback capture's magnitude spectrum: one normalized
/// magnitude (0..1, dB-mapped with a −60 dB floor) per FFT bin plus the sample rate the
/// bins were computed at. Produced on the capture thread and swapped by reference, so
/// consumers always read a consistent frame without locking.
/// </summary>
public sealed class SpectrumFrame
{
    public static SpectrumFrame Empty { get; } = new(Array.Empty<float>(), 48000, timestampMs: 0);

    public SpectrumFrame(float[] magnitudes, int sampleRate, long timestampMs)
    {
        Magnitudes = magnitudes ?? throw new ArgumentNullException(nameof(magnitudes));
        SampleRate = sampleRate;
        TimestampMs = timestampMs;
    }

    public float[] Magnitudes { get; }

    public int SampleRate { get; }

    public long TimestampMs { get; }

    /// <summary>
    /// Peak bin magnitude from bin 1 upward — bin 0 is DC and excluded everywhere else
    /// (band mapping never reads it), so a DC-offset signal cannot hold the silence
    /// detector open. This is the silence detector's signal.
    /// </summary>
    public float Peak()
    {
        float peak = 0;
        for (var i = 1; i < Magnitudes.Length; i++)
        {
            if (Magnitudes[i] > peak)
            {
                peak = Magnitudes[i];
            }
        }

        return peak;
    }
}

/// <summary>
/// Raw source of loopback magnitude frames. The app layer provides the Windows WASAPI
/// loopback implementation; tests inject a fake. <see cref="Latest"/> is null while the
/// capture is not running (no demand, start failed, or stopped); <see cref="TryStart"/>
/// fails when no usable output device exists.
/// </summary>
public interface ISpectrumSource
{
    /// <summary>The most recent captured frame, or null while not capturing.</summary>
    SpectrumFrame? Latest { get; }

    /// <summary>Whether the capture is currently running against a device.</summary>
    bool IsRunning { get; }

    /// <summary>Attempts to start capturing the default output device; false when unavailable.</summary>
    bool TryStart();

    /// <summary>Stops capturing and releases the device.</summary>
    void Stop();
}
