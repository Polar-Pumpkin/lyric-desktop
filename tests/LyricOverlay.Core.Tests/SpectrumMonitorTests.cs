using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.Core.Tests;

public sealed class SpectrumMonitorTests
{
    private readonly FakeClock _clock = new();
    private readonly FakeSource _source = new();

    private SpectrumMonitor NewMonitor() => new(_source, _clock);

    [Fact]
    public void NoDemand_NeverStartsCapture()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.Update();
        _clock.MonotonicMs = 1_000;
        monitor.Update();

        Assert.Equal(0, _source.StartCount);
        Assert.False(monitor.IsActive);
        Assert.Null(monitor.Frame);
    }

    [Fact]
    public void Demand_StartsCaptureOnNextUpdate()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();

        Assert.True(_source.IsRunning);
        Assert.Equal(1, _source.StartCount);
    }

    [Fact]
    public void DemandDropped_StopsCapture_AndClearsState()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();
        _source.Latest = AudibleFrame(1_000);

        monitor.SetDemand(false);

        Assert.False(_source.IsRunning);
        Assert.Null(monitor.Frame);
        Assert.False(monitor.IsActive);
    }

    [Fact]
    public void StartFailure_RetriesWithBackoff()
    {
        var monitor = NewMonitor();
        _source.NextStartSucceeds = false;
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();
        Assert.Equal(1, _source.StartCount);

        _clock.MonotonicMs = 999;
        monitor.Update();
        Assert.Equal(1, _source.StartCount);

        _clock.MonotonicMs = 1_000;
        monitor.Update();
        Assert.Equal(2, _source.StartCount);

        _clock.MonotonicMs = 2_999;
        monitor.Update();
        Assert.Equal(2, _source.StartCount);

        _clock.MonotonicMs = 3_000;
        monitor.Update();
        Assert.Equal(3, _source.StartCount);

        Assert.False(monitor.IsActive);
        Assert.Null(monitor.Frame);
    }

    [Fact]
    public void Backoff_ResetsAfterDemandCycle()
    {
        var monitor = NewMonitor();
        _source.NextStartSucceeds = false;
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();
        Assert.Equal(1, _source.StartCount);

        _clock.MonotonicMs = 5_000;
        monitor.SetDemand(false);
        _clock.MonotonicMs = 6_000;
        monitor.SetDemand(true);
        monitor.Update();
        Assert.Equal(2, _source.StartCount);

        // Backoff restarted from the base: next retry is one base interval later.
        _clock.MonotonicMs = 6_999;
        monitor.Update();
        Assert.Equal(2, _source.StartCount);
        _clock.MonotonicMs = 7_000;
        monitor.Update();
        Assert.Equal(3, _source.StartCount);
    }

    [Fact]
    public void RetryEventually_SucceedsAndResumes()
    {
        var monitor = NewMonitor();
        _source.NextStartSucceeds = false;
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();

        _source.NextStartSucceeds = true;
        _clock.MonotonicMs = 1_000;
        monitor.Update();

        Assert.True(_source.IsRunning);
        Assert.Equal(2, _source.StartCount);
    }

    [Fact]
    public void NoFrameYet_StaysInactive()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();

        Assert.Null(monitor.Frame);
        Assert.False(monitor.IsActive);
    }

    [Fact]
    public void AudibleFrame_ActiveAndPassesThrough()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 1_000;
        monitor.SetDemand(true);
        monitor.Update();
        var frame = AudibleFrame(1_100);
        _source.Latest = frame;
        _clock.MonotonicMs = 1_200;
        monitor.Update();

        Assert.Same(frame, monitor.Frame);
        Assert.True(monitor.IsActive);
    }

    [Fact]
    public void Silence_StaysActiveWithinGrace_ThenInactive()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 1_000;
        monitor.SetDemand(true);
        monitor.Update();
        _source.Latest = AudibleFrame(1_100);
        _clock.MonotonicMs = 1_200;
        monitor.Update();
        Assert.True(monitor.IsActive);

        _source.Latest = SilentFrame(1_300);
        _clock.MonotonicMs = 1_400; // 200 ms after the last audible update
        monitor.Update();
        Assert.True(monitor.IsActive);

        _clock.MonotonicMs = 1_499; // 299 ms
        monitor.Update();
        Assert.True(monitor.IsActive);

        _clock.MonotonicMs = 1_500; // 300 ms — grace elapsed
        monitor.Update();
        Assert.False(monitor.IsActive);
    }

    [Fact]
    public void AudibleAgain_InstantlyReactivates()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();
        _source.Latest = AudibleFrame(100);
        _clock.MonotonicMs = 200;
        monitor.Update();

        _source.Latest = SilentFrame(2_000);
        _clock.MonotonicMs = 2_500;
        monitor.Update();
        Assert.False(monitor.IsActive);

        _source.Latest = AudibleFrame(2_600);
        _clock.MonotonicMs = 2_700;
        monitor.Update();
        Assert.True(monitor.IsActive);
    }

    [Fact]
    public void SilentStart_NeverActivates()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(true);
        monitor.Update();
        _source.Latest = SilentFrame(100);
        _clock.MonotonicMs = 5_000;
        monitor.Update();

        Assert.False(monitor.IsActive);
        Assert.NotNull(monitor.Frame);
    }

    // ------------------------------------------------------------------
    // Merged demand + audio features (audio-reactive dynamics)
    // ------------------------------------------------------------------

    [Fact]
    public void FeaturesDemandAlone_StartsCapture()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(spectrumDemand: false, featuresDemand: true);
        monitor.Update();

        Assert.True(_source.IsRunning);
        Assert.Equal(1, _source.StartCount);
    }

    [Fact]
    public void FeaturesDemandDropped_SpectrumDemandKeepsCaptureRunning()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(spectrumDemand: false, featuresDemand: true);
        monitor.Update();
        _source.Latest = AudibleFrame(100);
        _clock.MonotonicMs = 200;
        monitor.Update();
        Assert.True(monitor.IsActive);

        monitor.SetDemand(spectrumDemand: true, featuresDemand: false);
        _clock.MonotonicMs = 300;
        monitor.Update();

        Assert.True(_source.IsRunning);
        Assert.Equal(1, _source.StartCount);
        Assert.Equal(0, _source.StopCount);
        Assert.True(monitor.IsActive);
    }

    [Fact]
    public void AllDemandDropped_StopsAndClearsFeatures()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(spectrumDemand: true, featuresDemand: true);
        monitor.Update();
        _source.Latest = AudibleFrame(100);
        _clock.MonotonicMs = 200;
        monitor.Update();
        Assert.NotNull(monitor.Features);

        monitor.SetDemand(spectrumDemand: false, featuresDemand: false);

        Assert.False(_source.IsRunning);
        Assert.Null(monitor.Features);
        Assert.Null(monitor.Frame);
    }

    [Fact]
    public void Features_ExtractedFromCurrentFrame()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(spectrumDemand: false, featuresDemand: true);
        monitor.Update();
        var frame = AudibleFrame(1_000);
        _source.Latest = frame;
        _clock.MonotonicMs = 1_100;
        monitor.Update();
        var features = monitor.Features;

        Assert.NotNull(features);
        Assert.Equal(1_000, features!.TimestampMs);
        Assert.True(features.IsActive);
        Assert.True(features.Level > 0f);
    }

    [Fact]
    public void Features_BassHitFlagsBeat()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(spectrumDemand: false, featuresDemand: true);
        for (var i = 1; i <= 5; i++)
        {
            _source.Latest = QuietBassFrame(i * 100L);
            _clock.MonotonicMs = i * 100L + 50;
            monitor.Update();
        }

        _source.Latest = BassHitFrame(600);
        _clock.MonotonicMs = 650;
        monitor.Update();

        Assert.NotNull(monitor.Features);
        Assert.True(monitor.Features!.Beat);
        Assert.True(monitor.Features.Bass > 0.04f);
    }

    [Fact]
    public void Features_NullWhileNoFrameYet()
    {
        var monitor = NewMonitor();
        _clock.MonotonicMs = 0;
        monitor.SetDemand(spectrumDemand: false, featuresDemand: true);
        monitor.Update();

        Assert.Null(monitor.Frame);
        Assert.Null(monitor.Features);
    }

    private static SpectrumFrame AudibleFrame(long timestampMs)
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[50] = 0.5f;
        return new SpectrumFrame(magnitudes, 48000, timestampMs);
    }

    private static SpectrumFrame SilentFrame(long timestampMs)
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[50] = 0.001f;
        return new SpectrumFrame(magnitudes, 48000, timestampMs);
    }

    /// <summary>Low-level bass energy (bin 3 ≈ 70 Hz at 48 kHz) below the beat floor — establishes the short-term mean.</summary>
    private static SpectrumFrame QuietBassFrame(long timestampMs)
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[3] = 0.05f;
        return new SpectrumFrame(magnitudes, 48000, timestampMs);
    }

    /// <summary>A bass hit above the beat floor and any plausible short-term mean.</summary>
    private static SpectrumFrame BassHitFrame(long timestampMs)
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[3] = 0.5f;
        return new SpectrumFrame(magnitudes, 48000, timestampMs);
    }

    private sealed class FakeSource : ISpectrumSource
    {
        public SpectrumFrame? Latest { get; set; }

        public bool IsRunning { get; set; }

        public int StartCount { get; private set; }

        public int StopCount { get; private set; }

        public bool NextStartSucceeds { get; set; } = true;

        public bool TryStart()
        {
            StartCount++;
            if (!NextStartSucceeds)
            {
                return false;
            }

            IsRunning = true;
            return true;
        }

        public void Stop()
        {
            StopCount++;
            IsRunning = false;
            Latest = null;
        }
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }
}
