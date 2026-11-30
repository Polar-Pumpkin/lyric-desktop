namespace LyricOverlay.Core.Playback;

/// <summary>
/// A raw poll snapshot from the music player. <see cref="PositionRaw"/> is in whatever
/// unit the player reports; <see cref="ProgressTracker"/> normalizes it to seconds
/// via its scale factor.
/// </summary>
/// <param name="TrackId">Current track id, or null when nothing is playing.</param>
/// <param name="PositionRaw">Playback position in the player's raw unit.</param>
/// <param name="SampledAtMonotonicMs">Monotonic clock reading at sampling time.</param>
public readonly record struct PlaybackSnapshot(string? TrackId, double PositionRaw, long SampledAtMonotonicMs);

/// <summary>Result of feeding one poll snapshot into <see cref="ProgressTracker.Update"/>.</summary>
/// <param name="TrackId">Track id after this update, or null when nothing is playing.</param>
/// <param name="PositionSeconds">Normalized position as reported by this snapshot.</param>
/// <param name="TrackChanged">True on the update where the track id changed (including clearing).</param>
public readonly record struct PlaybackUpdate(
    string? TrackId,
    double PositionSeconds,
    bool TrackChanged);

/// <summary>
/// Tracks playback progress from periodic player polls. Between polls the position is
/// linearly extrapolated from the last baseline using a monotonic clock. Stalled positions
/// are detected as pause, backward/large-forward jumps are absorbed by re-baselining, and
/// track id changes reset the baseline.
/// </summary>
public sealed class ProgressTracker
{
    private const double StallEpsilonSeconds = 0.25;
    private const long StallMinElapsedMs = 750;
    private const double ForwardSeekToleranceSeconds = 2.5;

    private readonly IClock _clock;
    private readonly double _positionToSecondsScale;

    private string? _trackId;
    private double _baselinePositionSeconds;
    private long _baselineMonotonicMs;
    private bool _isPlaying;

    public ProgressTracker(IClock clock, double positionToSecondsScale = 1.0)
    {
        _clock = clock;
        _positionToSecondsScale = positionToSecondsScale;
    }

    /// <summary>
    /// The current track id, or null when nothing is playing.
    /// </summary>
    public string? TrackId => _trackId;

    /// <summary>Whether playback is currently extrapolating (false while paused).</summary>
    public bool IsPlaying => _isPlaying;

    /// <param name="snapshot">The polled position.</param>
    /// <param name="isPlaying">
    /// Explicit play state when the player reports one (YesPlayMusic 3.0 MCP does). When null,
    /// pause is inferred from a position that fails to advance.
    /// </param>
    public PlaybackUpdate Update(PlaybackSnapshot snapshot, bool? isPlaying = null)
    {
        var now = snapshot.SampledAtMonotonicMs;
        var position = snapshot.PositionRaw * _positionToSecondsScale;

        if (string.IsNullOrEmpty(snapshot.TrackId))
        {
            var changed = _trackId is not null;
            _trackId = null;
            _isPlaying = false;
            _baselinePositionSeconds = 0;
            _baselineMonotonicMs = now;
            return new PlaybackUpdate(null, 0, changed);
        }

        if (snapshot.TrackId != _trackId)
        {
            _trackId = snapshot.TrackId;
            _isPlaying = isPlaying ?? true;
            _baselinePositionSeconds = position;
            _baselineMonotonicMs = now;
            return new PlaybackUpdate(_trackId, position, true);
        }

        if (isPlaying.HasValue)
        {
            _isPlaying = isPlaying.Value;
            _baselinePositionSeconds = position;
            _baselineMonotonicMs = now;
            return new PlaybackUpdate(_trackId, position, false);
        }

        var elapsedMs = now - _baselineMonotonicMs;
        var expectedDelta = elapsedMs / 1000.0;
        var actualDelta = position - _baselinePositionSeconds;

        if (elapsedMs >= StallMinElapsedMs && Math.Abs(actualDelta) <= StallEpsilonSeconds)
        {
            _isPlaying = false;
            _baselinePositionSeconds = position;
            _baselineMonotonicMs = now;
            return new PlaybackUpdate(_trackId, position, false);
        }

        _isPlaying = true;
        _baselinePositionSeconds = position;
        _baselineMonotonicMs = now;
        return new PlaybackUpdate(_trackId, position, false);
    }

    /// <summary>
    /// Extrapolated playback position (in seconds) at the given monotonic clock reading.
    /// </summary>
    public double PositionSecondsAtMonotonic(long monotonicMs)
    {
        if (_trackId is null)
        {
            return 0;
        }

        if (!_isPlaying)
        {
            return _baselinePositionSeconds;
        }

        var elapsedSeconds = (monotonicMs - _baselineMonotonicMs) / 1000.0;
        return Math.Max(0, _baselinePositionSeconds + elapsedSeconds);
    }
}
