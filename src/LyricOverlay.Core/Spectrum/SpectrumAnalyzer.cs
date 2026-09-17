using System.Buffers;
using System.Numerics;

namespace LyricOverlay.Core.Spectrum;

/// <summary>
/// Turns mono PCM samples into a normalized magnitude spectrum: a hand-written radix-2
/// FFT over a Hann window (keeping the zero-package dependency policy), with magnitudes
/// dB-mapped so a full-scale sine lands near 1.0 and everything below a −60 dB floor
/// clamps to 0. Pure math — the app layer feeds it loopback samples on its capture thread.
/// </summary>
public static class SpectrumAnalyzer
{
    public const int FftSize = 2048;

    /// <summary>Analysis hop in samples; 512 at 48 kHz ≈ 10.7 ms per frame (≈94 frames/s).</summary>
    public const int HopSize = 512;

    public const int BinCount = FftSize / 2;

    /// <summary>Dynamic range floor: bins below −60 dB clamp to zero.</summary>
    public const float DbFloor = -60f;

    /// <summary>A full-scale sine through the Hann window peaks at FftSize·(coherent gain 0.5)/2 = FftSize/4.</summary>
    private const float FullScaleAmplitude = FftSize / 4f;

    private static readonly float[] HannWindow = BuildHann();
    private static readonly float[] CosTable = BuildTwiddle(MathF.Cos);
    private static readonly float[] SinTable = BuildTwiddle(MathF.Sin);

    /// <summary>
    /// Computes the normalized magnitude spectrum of exactly <see cref="FftSize"/> mono
    /// samples. Returns <see cref="BinCount"/> values in [0, 1].
    /// </summary>
    public static float[] Transform(ReadOnlySpan<float> samples)
    {
        if (samples.Length != FftSize)
        {
            throw new ArgumentException($"Transform expects exactly {FftSize} samples, got {samples.Length}.", nameof(samples));
        }

        var re = ArrayPool<float>.Shared.Rent(FftSize);
        var im = ArrayPool<float>.Shared.Rent(FftSize);
        try
        {
            for (var i = 0; i < FftSize; i++)
            {
                re[i] = samples[i] * HannWindow[i];
                im[i] = 0f;
            }

            Fft(re, im);

            var magnitudes = new float[BinCount];
            for (var k = 0; k < BinCount; k++)
            {
                var magnitude = MathF.Sqrt(re[k] * re[k] + im[k] * im[k]) / FullScaleAmplitude;
                var db = magnitude <= 0f ? DbFloor : MathF.Log10(magnitude) * 20f;
                magnitudes[k] = Math.Clamp((db - DbFloor) / -DbFloor, 0f, 1f);
            }

            return magnitudes;
        }
        finally
        {
            ArrayPool<float>.Shared.Return(re);
            ArrayPool<float>.Shared.Return(im);
        }
    }

    private static float[] BuildHann()
    {
        var window = new float[FftSize];
        for (var i = 0; i < FftSize; i++)
        {
            window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / FftSize);
        }

        return window;
    }

    private static float[] BuildTwiddle(Func<float, float> f)
    {
        var table = new float[FftSize];
        for (var i = 0; i < FftSize; i++)
        {
            table[i] = f(-2 * MathF.PI * i / FftSize);
        }

        return table;
    }

    /// <summary>In-place iterative radix-2 Cooley–Tukey; <paramref name="re"/> length must be a power of two.</summary>
    private static void Fft(float[] re, float[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j |= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var step = n / len;
            var half = len >> 1;
            for (var i = 0; i < n; i += len)
            {
                for (var k = 0; k < half; k++)
                {
                    var tw = k * step;
                    var wr = CosTable[tw];
                    var wi = SinTable[tw];
                    var a = i + k;
                    var b = a + half;
                    var vr = re[b] * wr - im[b] * wi;
                    var vi = re[b] * wi + im[b] * wr;
                    re[b] = re[a] - vr;
                    im[b] = im[a] - vi;
                    re[a] += vr;
                    im[a] += vi;
                }
            }
        }
    }
}
