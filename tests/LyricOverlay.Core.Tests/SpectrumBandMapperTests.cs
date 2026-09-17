using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.Core.Tests;

public sealed class SpectrumBandMapperTests
{
    [Fact]
    public void SingleEnergizedBin_LandsInExactlyOneBand()
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[100] = 1f; // bin 100 ≈ 2344 Hz at 48 kHz
        var frame = new SpectrumFrame(magnitudes, 48000, timestampMs: 0);

        var bands = SpectrumBandMapper.Map(frame, bandCount: 48);

        var energized = bands.Select((v, i) => (v, i)).Where(p => p.v > 0.5f).Select(p => p.i).ToList();
        var band = Assert.Single(energized);
        // 2344 Hz in the 20 Hz..16 kHz log scale of 48 bands ≈ band 34; allow slop for edge rounding.
        Assert.InRange(band, 30, 38);
        Assert.Equal(1f, bands[band]);
    }

    [Fact]
    public void TwoEnergizedBins_HigherFrequencyMapsToHigherBand()
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[100] = 1f;
        magnitudes[500] = 1f;
        var frame = new SpectrumFrame(magnitudes, 48000, timestampMs: 0);

        var bands = SpectrumBandMapper.Map(frame, bandCount: 48);
        var hot = bands.Select((v, i) => (v, i)).Where(p => p.v > 0.5f).Select(p => p.i).ToList();

        Assert.True(hot.Count >= 2);
        Assert.True(hot[1] > hot[0]);
    }

    [Fact]
    public void BandsCoverTheAudibleRange_WithoutDeadBands()
    {
        foreach (var bandCount in new[] { 8, 48, 160 })
        {
            var magnitudes = new float[SpectrumAnalyzer.BinCount];
            for (var b = 1; b < SpectrumAnalyzer.BinCount; b++)
            {
                magnitudes[b] = 1f;
            }

            var frame = new SpectrumFrame(magnitudes, 48000, timestampMs: 0);

            var bands = SpectrumBandMapper.Map(frame, bandCount);
            Assert.Equal(bandCount, bands.Length);
            Assert.All(bands, v => Assert.True(v > 0f, $"a band saw no bins at bandCount {bandCount}"));
        }
    }

    [Fact]
    public void UniformValues_PassThroughAsStored()
    {
        var magnitudes = Enumerable.Repeat(0.5f, SpectrumAnalyzer.BinCount).ToArray();
        var frame = new SpectrumFrame(magnitudes, 48000, timestampMs: 0);

        var bands = SpectrumBandMapper.Map(frame, bandCount: 8);

        // Frame magnitudes are already dB-normalized (0.5 = −30 dB); mapping just aggregates them.
        Assert.All(bands, v => Assert.InRange(v, 0.49f, 0.51f));
    }

    [Fact]
    public void GainShifts_DbDomain()
    {
        var magnitudes = Enumerable.Repeat(0.5f, SpectrumAnalyzer.BinCount).ToArray();
        var frame = new SpectrumFrame(magnitudes, 48000, timestampMs: 0);

        var boosted = SpectrumBandMapper.Map(frame, bandCount: 8, SpectrumBandMapper.SensitivityToDbShift(2.0));
        var cut = SpectrumBandMapper.Map(frame, bandCount: 8, SpectrumBandMapper.SensitivityToDbShift(0.25));

        // +6 dB → +0.1 in the normalized (−60..0 dB) domain: 0.5 → 0.6; −12 dB → −0.2: 0.5 → 0.3.
        Assert.All(boosted, v => Assert.InRange(v, 0.58f, 0.62f));
        Assert.All(cut, v => Assert.InRange(v, 0.28f, 0.32f));
    }

    [Fact]
    public void SensitivityToDbShift_KnownValues()
    {
        Assert.Equal(0f, SpectrumBandMapper.SensitivityToDbShift(1.0), 3);
        Assert.Equal(20f, SpectrumBandMapper.SensitivityToDbShift(10.0), 1);
        Assert.Equal(-20f, SpectrumBandMapper.SensitivityToDbShift(0.1), 1);
    }

    [Fact]
    public void EmptyFrame_ProducesAllZeros()
    {
        var bands = SpectrumBandMapper.Map(SpectrumFrame.Empty, bandCount: 48);

        Assert.Equal(48, bands.Length);
        Assert.All(bands, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void InvalidBandCount_Throws()
    {
        var frame = new SpectrumFrame(new float[SpectrumAnalyzer.BinCount], 48000, timestampMs: 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => SpectrumBandMapper.Map(frame, 0));
    }

    [Fact]
    public void NullFrame_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SpectrumBandMapper.Map(null!, 48));
    }
}
