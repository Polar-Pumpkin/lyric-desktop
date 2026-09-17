using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.Core.Tests;

public sealed class SpectrumSmootherTests
{
    [Fact]
    public void ZeroSmoothing_FollowsTargetImmediately()
    {
        var smoother = new SpectrumSmoother(bandCount: 4, smoothing: 0);

        var rising = smoother.Apply(new float[] { 0.8f, 0.8f, 0.8f, 0.8f }, dtSeconds: 1.0 / 60).ToArray();
        var falling = smoother.Apply(new float[] { 0.1f, 0.2f, 0f, 0f }, dtSeconds: 1.0 / 60);

        Assert.Equal(new[] { 0.8f, 0.8f, 0.8f, 0.8f }, rising);
        Assert.Equal(new[] { 0.1f, 0.2f, 0f, 0f }, falling);
    }

    [Fact]
    public void RisingTarget_AppliesImmediately_AtAnySmoothing()
    {
        var smoother = new SpectrumSmoother(bandCount: 2, smoothing: 0.9);

        var values = smoother.Apply(new float[] { 0.7f, 1f }, dtSeconds: 1.0 / 60);

        Assert.Equal(new[] { 0.7f, 1f }, values);
    }

    [Fact]
    public void FallingTarget_DecaysExponentially()
    {
        const double smoothing = 0.5;
        var smoother = new SpectrumSmoother(bandCount: 1, smoothing);

        smoother.Apply(new float[] { 1f }, 0.016);
        var after = smoother.Apply(new float[] { 0f }, 1.0);

        // Per-second retention is 10^(-3·smoothing): 0.316^1 for smoothing 0.5.
        var expected = (float)Math.Pow(10, -3 * smoothing);
        Assert.Equal(expected, after[0], 3);
    }

    [Fact]
    public void Decay_IsFrameRateIndependent()
    {
        const double smoothing = 0.5;
        var bigStep = new SpectrumSmoother(bandCount: 1, smoothing);
        var smallSteps = new SpectrumSmoother(bandCount: 1, smoothing);

        bigStep.Apply(new float[] { 1f }, 0.016);
        smallSteps.Apply(new float[] { 1f }, 0.016);
        var oneShot = bigStep.Apply(new float[] { 0f }, 1.0);
        for (var i = 0; i < 60; i++)
        {
            smallSteps.Apply(new float[] { 0f }, 1.0 / 60);
        }

        Assert.Equal(oneShot[0], smallSteps.Apply(new float[] { 0f }, 0)[0], 4);
    }

    [Fact]
    public void Silence_DecaysNearZero()
    {
        var smoother = new SpectrumSmoother(bandCount: 1, smoothing: 0.5);
        smoother.Apply(new float[] { 1f }, 0.016);

        for (var i = 0; i < 600; i++)
        {
            smoother.Apply(new float[] { 0f }, 1.0 / 60);
        }

        Assert.True(smoother.Apply(new float[] { 0f }, 0)[0] < 0.001f);
    }

    [Fact]
    public void OutOfRangeInputs_ClampToUnit()
    {
        var smoother = new SpectrumSmoother(bandCount: 2, smoothing: 0);

        var values = smoother.Apply(new float[] { 2.5f, -1f }, 0.016);

        Assert.Equal(new[] { 1f, 0f }, values);
    }

    [Fact]
    public void BandCountChange_Reallocates()
    {
        var smoother = new SpectrumSmoother(bandCount: 4, smoothing: 0.5);
        smoother.Apply(new float[] { 0.5f, 0.5f, 0.5f, 0.5f }, 0.016);

        var values = smoother.Apply(new float[] { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f }, 0.016);

        Assert.Equal(8, values.Length);
        Assert.All(values, v => Assert.Equal(1f, v));
    }
}
