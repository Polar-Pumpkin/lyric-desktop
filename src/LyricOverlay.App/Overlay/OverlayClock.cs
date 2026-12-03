using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Spectrum;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Overlay;

/// <summary>What the player currently reports; position is already extrapolated to "now".</summary>
public sealed record TrackSnapshot(
    bool HasTrack,
    string Title,
    string Artists,
    string? CoverUrl,
    double PositionSeconds,
    double DurationSeconds,
    LyricsDocument? Lyrics)
{
    public static TrackSnapshot None { get; } = new(false, "", "", null, 0, 0, null);
}

/// <summary>Audio state for one frame.</summary>
public readonly record struct AudioSnapshot(SpectrumFrame? Spectrum, bool SpectrumActive, AudioFeatures? Features, VolumeState? Volume);

/// <summary>
/// Turns playback, audio and time into one <see cref="FrameContext"/> per rendered frame.
/// In edit mode without a track it substitutes looping sample content, so every element has
/// something to show while being placed. The breath/pulse envelope is shared by all elements.
/// </summary>
public sealed class OverlayClock
{
    private const double FirstFrameSeconds = 1.0 / 60;
    private const double MaxFrameSeconds = 0.5;

    private readonly DynamicsEnvelope _envelope = new(0.6, 1.0);
    private LyricsDocument? _sampleLyrics;
    private double _lastNow = double.NaN;

    public FrameContext Next(double nowSeconds, bool editing, TrackSnapshot playback, AudioSnapshot audio, DynamicsConfig dynamics, DateTime? localTime = null,
        Core.SystemStatus.SystemMetrics? metrics = null)
    {
        var dt = double.IsNaN(_lastNow) ? FirstFrameSeconds : Math.Clamp(nowSeconds - _lastNow, 0, MaxFrameSeconds);
        _lastNow = nowSeconds;

        _envelope.BreathWeight = dynamics.BreathWeight;
        _envelope.PulseWeight = dynamics.PulseWeight;
        var (breath, pulse) = dynamics.Enabled
            ? _envelope.Update(audio.Features ?? AudioFeatures.Idle, dt)
            : (0f, 0f);

        var sample = editing && !playback.HasTrack;
        var title = sample ? SampleContent.Title : playback.Title;
        var artists = sample ? SampleContent.Artists : playback.Artists;
        var duration = sample ? SampleContent.DurationSeconds : playback.DurationSeconds;
        var position = sample ? nowSeconds % SampleContent.DurationSeconds : playback.PositionSeconds;
        var lyrics = sample ? (_sampleLyrics ??= SampleContent.Lyrics()) : playback.Lyrics;
        var volume = audio.Volume ?? (editing ? SampleContent.Volume : null);

        var (index, fraction) = lyrics is { Lines.Count: > 0 }
            ? LyricLineLocator.Locate(position, lyrics.Lines)
            : (-1, 0d);

        return new FrameContext
        {
            NowSeconds = nowSeconds,
            DeltaSeconds = dt,
            Editing = editing,
            HasTrack = playback.HasTrack || sample,
            Title = title,
            Artists = artists,
            CoverUrl = sample ? null : playback.CoverUrl,
            PositionSeconds = position,
            DurationSeconds = duration,
            Lyrics = lyrics,
            LineIndex = index,
            LineFraction = fraction,
            Spectrum = audio.Spectrum,
            SpectrumActive = audio.SpectrumActive,
            Volume = volume,
            Features = audio.Features ?? AudioFeatures.Idle,
            Breath = breath,
            Pulse = pulse,
            LocalTime = localTime ?? DateTime.Now,
            Metrics = metrics,
        };
    }
}
