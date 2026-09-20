using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.Core.Tests;

public sealed class AudioFeaturesExtractorTests
{
    private readonly AudioFeaturesExtractor _extractor = new();

    [Fact]
    public void Silence_ZeroLevelZeroBassNoBeat()
    {
        var features = _extractor.Process(Frame(timestampMs: 100, bin3: 0f), isActive: true);

        Assert.Equal(0f, features.Level);
        Assert.Equal(0f, features.Bass);
        Assert.False(features.Beat);
        Assert.True(features.IsActive);
    }

    [Fact]
    public void NullFrame_IdleFeatures()
    {
        var features = _extractor.Process(null, isActive: false);

        Assert.Same(AudioFeatures.Idle, features);
    }

    [Fact]
    public void BassEnergy_LandsInBassButNotHighFrequency()
    {
        var features = _extractor.Process(Frame(timestampMs: 100, bin3: 0.5f), isActive: true);

        // Bass is the band mean: one live bin of six yields a sixth of its magnitude.
        Assert.True(features.Bass > 0.05f);
        Assert.True(features.Level > 0f && features.Level < features.Bass);
    }

    [Fact]
    public void HighFrequencyEnergy_ContributesLevelButNotBass()
    {
        var features = _extractor.Process(Frame(timestampMs: 100, bin400: 0.5f), isActive: true);

        Assert.True(features.Level > 0.0001f);
        Assert.True(features.Bass < 0.001f);
    }

    [Fact]
    public void Level_MonotonicInOverallGain()
    {
        var quiet = _extractor.Process(Frame(timestampMs: 100, bin3: 0.1f, bin400: 0.1f), isActive: true);
        var loud = _extractor.Process(Frame(timestampMs: 200, bin3: 0.4f, bin400: 0.4f), isActive: true);

        Assert.True(loud.Level > quiet.Level);
    }

    [Fact]
    public void QuietThenLoudBass_FiresOneBeat()
    {
        FeedQuietBass();
        var loud = _extractor.Process(Frame(timestampMs: 600, bin3: 0.5f), isActive: true);

        Assert.True(loud.Beat);
    }

    [Fact]
    public void BeatWithinRefractory_DoesNotFireAgain()
    {
        FeedQuietBass();
        Assert.True(_extractor.Process(Frame(timestampMs: 1_000, bin3: 0.5f), isActive: true).Beat);

        // 100 ms later: inside the 150 ms refractory window — no second beat.
        Assert.False(_extractor.Process(Frame(timestampMs: 1_100, bin3: 0.5f), isActive: true).Beat);

        // 200 ms after the first beat: refractory elapsed — beats again.
        Assert.True(_extractor.Process(Frame(timestampMs: 1_200, bin3: 0.5f), isActive: true).Beat);
    }

    [Fact]
    public void BassBelowAbsoluteFloor_NeverBeats()
    {
        FeedFrames(timestampMs => Frame(timestampMs, bin3: 0.01f), count: 5);
        Assert.False(_extractor.Process(Frame(timestampMs: 500, bin3: 0.03f), isActive: true).Beat);
    }

    [Fact]
    public void InactivePipeline_NeverBeats()
    {
        FeedQuietBass();
        Assert.False(_extractor.Process(Frame(timestampMs: 600, bin3: 0.5f), isActive: false).Beat);
    }

    [Fact]
    public void SameFrameRepeated_ReturnsCachedFeatures()
    {
        var frame = Frame(timestampMs: 100, bin3: 0.5f);
        var first = _extractor.Process(frame, isActive: true);
        var second = _extractor.Process(frame, isActive: true);

        Assert.Same(first, second);
        Assert.Equal(first.Level, second.Level);
        Assert.Equal(first.Bass, second.Bass);
    }

    [Fact]
    public void SameFrameRepeated_IsActiveFlip_RestampsActivity()
    {
        var frame = Frame(timestampMs: 100, bin3: 0.5f);
        _extractor.Process(frame, isActive: true);
        var flipped = _extractor.Process(frame, isActive: false);

        Assert.False(flipped.IsActive);
        Assert.Equal(100, flipped.TimestampMs);
    }

    [Fact]
    public void BeatCarriesFrameTimestamp()
    {
        FeedQuietBass();
        var loud = _extractor.Process(Frame(timestampMs: 777, bin3: 0.5f), isActive: true);

        Assert.True(loud.Beat);
        Assert.Equal(777, loud.TimestampMs);
    }

    private void FeedQuietBass() => FeedFrames(timestampMs => Frame(timestampMs, bin3: 0.05f), count: 5);

    private void FeedFrames(Func<long, SpectrumFrame> make, int count)
    {
        for (var i = 0; i < count; i++)
        {
            _extractor.Process(make((i + 1) * 100L), isActive: true);
        }
    }

    /// <summary>Hand-built 48 kHz frame (bin ≈ 23.4 Hz): bin 3 ≈ 70 Hz sits in the bass band, bin 400 ≈ 9.4 kHz outside it.</summary>
    private static SpectrumFrame Frame(long timestampMs, float bin3 = 0f, float bin400 = 0f)
    {
        var magnitudes = new float[SpectrumAnalyzer.BinCount];
        magnitudes[3] = bin3;
        if (magnitudes.Length > 400)
        {
            magnitudes[400] = bin400;
        }

        return new SpectrumFrame(magnitudes, 48000, timestampMs);
    }
}
