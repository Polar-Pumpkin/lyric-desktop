using LyricOverlay.Core.Audio;

namespace LyricOverlay.Core.Tests;

public sealed class DynamicsEnvelopeTests
{
    [Fact]
    public void SteadyActiveLevel_BreathConvergesToGainedLevel()
    {
        var envelope = NewEnvelope(breathWeight: 1.0, pulseWeight: 1.0);
        var features = Features(level: 0.5f, isActive: true);

        var (breath, _) = Advance(envelope, features, seconds: 5.0, step: 0.016);

        // Level 0.5 × gain 2 clamps to the 0..1 target; converged.
        Assert.Equal(1.0f, breath, 2);
    }

    [Fact]
    public void ZeroWeightChannel_StaysZero()
    {
        var envelope = NewEnvelope(breathWeight: 0.6, pulseWeight: 0.0);

        var (_, pulse) = Advance(envelope, Features(level: 0.5f, isActive: true, beat: true), seconds: 1.0, step: 0.016);

        Assert.Equal(0f, pulse);
    }

    [Fact]
    public void Beat_PulsesToFullThenDecays()
    {
        var envelope = NewEnvelope(breathWeight: 1.0, pulseWeight: 1.0);
        var beat = Features(level: 0.5f, isActive: true, beat: true);
        var plain = Features(level: 0.5f, isActive: true);

        envelope.Update(beat, 0.016);
        var (_, pulseAt150) = envelope.Update(plain, DynamicsEnvelope.PulseTauSeconds);
        var (_, pulseAfter) = Advance(envelope, plain, seconds: 0.45, step: 0.016);

        Assert.True(pulseAt150 is > 0.3f and < 0.45f); // one τ later ≈ e⁻¹
        Assert.True(pulseAfter < 0.05f);
    }

    [Fact]
    public void BeatOnInactivePipeline_DoesNotPulse()
    {
        var envelope = NewEnvelope(breathWeight: 1.0, pulseWeight: 1.0);

        var (_, pulse) = envelope.Update(Features(level: 0.5f, beat: true, isActive: false), 0.016);

        Assert.Equal(0f, pulse);
    }

    [Fact]
    public void InactivePipeline_SettlesToRestWithinOneSecond()
    {
        var envelope = NewEnvelope(breathWeight: 1.0, pulseWeight: 1.0);
        Advance(envelope, Features(level: 0.5f, isActive: true), seconds: 3.0, step: 0.016);
        envelope.Update(Features(level: 0.5f, isActive: true, beat: true), 0.016);

        var (breath, pulse) = Advance(envelope, Features(level: 0f, isActive: false), seconds: 1.0, step: 0.016);

        Assert.True(breath < 0.1f);
        Assert.True(pulse < 0.1f);
    }

    [Fact]
    public void FrameRateIndependent_SameResultAcrossStepSizes()
    {
        var coarse = NewEnvelope(breathWeight: 0.8, pulseWeight: 0.5);
        var fine = NewEnvelope(breathWeight: 0.8, pulseWeight: 0.5);
        var features = Features(level: 0.4f, isActive: true);

        var (coarseBreath, coarsePulse) = Advance(coarse, features, seconds: 1.0, step: 0.1);
        var (fineBreath, finePulse) = Advance(fine, features, seconds: 1.0, step: 0.001);

        Assert.Equal(coarseBreath, fineBreath, 3);
        Assert.Equal(coarsePulse, finePulse, 3);
    }

    [Fact]
    public void ZeroDt_ReturnsCurrentState()
    {
        var envelope = NewEnvelope(breathWeight: 1.0, pulseWeight: 1.0);
        Advance(envelope, Features(level: 0.5f, isActive: true), seconds: 1.0, step: 0.016);
        var before = envelope.Update(Features(level: 0f, isActive: true), 0.016);
        var after = envelope.Update(Features(level: 0f, isActive: true), 0.0);

        Assert.Equal(before.Breath, after.Breath);
        Assert.Equal(before.Pulse, after.Pulse);
    }

    private static DynamicsEnvelope NewEnvelope(double breathWeight, double pulseWeight)
        => new(breathWeight, pulseWeight);

    private static AudioFeatures Features(float level, bool isActive, bool beat = false)
        => new(level, bass: level, beat, timestampMs: 0, isActive);

    private static (float Breath, float Pulse) Advance(
        DynamicsEnvelope envelope, AudioFeatures features, double seconds, double step)
    {
        var last = (Breath: 0f, Pulse: 0f);
        var steps = (int)Math.Round(seconds / step);
        for (var i = 0; i < steps; i++)
        {
            last = envelope.Update(features, step);
        }

        return last;
    }
}
