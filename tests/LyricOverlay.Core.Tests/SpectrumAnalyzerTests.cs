using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.Core.Tests;

public sealed class SpectrumAnalyzerTests
{
    [Fact]
    public void Sine440Hz_PeaksAtExpectedBin()
    {
        const int sampleRate = 48000;
        var samples = Sine(440, sampleRate, amplitude: 1.0f);

        var magnitudes = SpectrumAnalyzer.Transform(samples);

        var peakBin = MaxIndex(magnitudes);
        // Bin width = 48000 / 2048 ≈ 23.4 Hz → 440 Hz lands in bin 19 (with leakage).
        Assert.Equal(19, peakBin);
        Assert.True(magnitudes[peakBin] >= 0.75f, $"full-scale sine should normalize near 1.0, got {magnitudes[peakBin]}");
        Assert.True(magnitudes[10] < 0.1f, $"far sidelobes should be near the floor, got {magnitudes[10]}");
    }

    [Fact]
    public void ZeroInput_ProducesAllZeros()
    {
        var magnitudes = SpectrumAnalyzer.Transform(new float[SpectrumAnalyzer.FftSize]);

        Assert.All(magnitudes, m => Assert.Equal(0f, m));
    }

    [Fact]
    public void MultiTone_MatchesNaiveDft()
    {
        const int sampleRate = 48000;
        var samples = new float[SpectrumAnalyzer.FftSize];
        for (var n = 0; n < samples.Length; n++)
        {
            samples[n] = 0.4f * MathF.Sin(2 * MathF.PI * 3000 * n / sampleRate)
                         + 0.2f * MathF.Sin(2 * MathF.PI * 7000 * n / sampleRate + 1f)
                         + 0.05f * MathF.Sin(2 * MathF.PI * 150 * n / sampleRate + 2f);
        }

        var magnitudes = SpectrumAnalyzer.Transform(samples);

        var expected = NaiveDftMagnitudes(samples);
        for (var k = 0; k < magnitudes.Length; k++)
        {
            Assert.True(MathF.Abs(magnitudes[k] - expected[k]) < 0.01f,
                $"bin {k}: {magnitudes[k]} vs naive DFT {expected[k]}");
        }
    }

    [Fact]
    public void ClippingLoudInput_ClampsToOne()
    {
        var samples = Sine(1000, 48000, amplitude: 100f);

        var magnitudes = SpectrumAnalyzer.Transform(samples);

        Assert.All(magnitudes, m => Assert.True(m is >= 0f and <= 1f, $"magnitude out of range: {m}"));
        Assert.Equal(1f, magnitudes.Max());
    }

    [Fact]
    public void WrongLengthInput_Throws()
    {
        Assert.Throws<ArgumentException>(() => SpectrumAnalyzer.Transform(new float[SpectrumAnalyzer.FftSize - 1]));
    }

    private static float[] Sine(float hz, int sampleRate, float amplitude)
    {
        var samples = new float[SpectrumAnalyzer.FftSize];
        for (var n = 0; n < samples.Length; n++)
        {
            samples[n] = amplitude * MathF.Sin(2 * MathF.PI * hz * n / sampleRate);
        }

        return samples;
    }

    /// <summary>O(N²) reference DFT with the same Hann window and normalization, for cross-checking the FFT.</summary>
    private static float[] NaiveDftMagnitudes(float[] samples)
    {
        var n = samples.Length;
        var result = new float[n / 2];
        var window = Enumerable.Range(0, n).Select(i => 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / n)).ToArray();
        for (var k = 0; k < n / 2; k++)
        {
            float re = 0, im = 0;
            for (var t = 0; t < n; t++)
            {
                var angle = 2 * MathF.PI * k * t / n;
                re += samples[t] * window[t] * MathF.Cos(angle);
                im -= samples[t] * window[t] * MathF.Sin(angle);
            }

            var magnitude = MathF.Sqrt(re * re + im * im) / (n / 4f);
            var db = magnitude <= 0 ? SpectrumAnalyzer.DbFloor : 20f * MathF.Log10(magnitude);
            result[k] = Math.Clamp((db - SpectrumAnalyzer.DbFloor) / -SpectrumAnalyzer.DbFloor, 0f, 1f);
        }

        return result;
    }

    private static int MaxIndex(float[] values)
    {
        var best = 0;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] > values[best])
            {
                best = i;
            }
        }

        return best;
    }
}
