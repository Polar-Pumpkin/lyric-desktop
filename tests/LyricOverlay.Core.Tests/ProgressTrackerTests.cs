using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Tests;

public sealed class ProgressTrackerTests
{
    private readonly FakeClock _clock = new();

    private ProgressTracker NewTracker(double scale = 1.0) => new(_clock, scale);

    private PlaybackSnapshot Snap(string? trackId, double position)
        => new(trackId, position, _clock.MonotonicMs);

    [Fact]
    public void FirstSnapshotForTrack_StartsPlayingAtGivenPosition()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 5_000;

        var update = tracker.Update(Snap("t1", 12.5));

        Assert.Equal("t1", update.TrackId);
        Assert.Equal(12.5, update.PositionSeconds);
        Assert.True(update.IsPlaying);
        Assert.True(update.TrackChanged);
        Assert.False(update.IsSeek);
    }

    [Fact]
    public void PositionExtrapolatesLinearlyBetweenPolls()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;
        tracker.Update(Snap("t1", 11));

        Assert.Equal(12.5, tracker.PositionSecondsAtMonotonic(2_500), 3);
    }

    [Fact]
    public void StalledPositionBetweenPolls_IsDetectedAsPause()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(Snap("t1", 10));

        Assert.False(update.IsPlaying);
        Assert.False(update.IsSeek);
        Assert.Equal(10, tracker.PositionSecondsAtMonotonic(5_000), 3);
    }

    [Fact]
    public void MovementAfterPause_ResumesPlayingWithoutSeek()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 3_000;

        var update = tracker.Update(Snap("t1", 10.5));

        Assert.True(update.IsPlaying);
        Assert.False(update.IsSeek);
    }

    [Fact]
    public void PositionMovingBackwards_IsReportedAsSeek()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 100));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(Snap("t1", 60));

        Assert.True(update.IsSeek);
        Assert.True(update.IsPlaying);
        Assert.Equal(60, update.PositionSeconds);
    }

    [Fact]
    public void LargeForwardJump_IsReportedAsSeek()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(Snap("t1", 90));

        Assert.True(update.IsSeek);
        Assert.Equal(90, update.PositionSeconds);
    }

    [Fact]
    public void NormalPlayback_IsNotReportedAsSeek()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(Snap("t1", 11));

        Assert.False(update.IsSeek);
        Assert.True(update.IsPlaying);
    }

    [Fact]
    public void TrackIdChange_ResetsPositionAndFlagsTrackChanged()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 100));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(Snap("t2", 3));

        Assert.True(update.TrackChanged);
        Assert.Equal("t2", update.TrackId);
        Assert.Equal(3, update.PositionSeconds);
        Assert.True(update.IsPlaying);

        _clock.MonotonicMs = 2_000;
        Assert.False(tracker.Update(Snap("t2", 4)).TrackChanged);
    }

    [Fact]
    public void TrackClearing_AfterPlaying_FlagsTrackChangedAndStops()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(Snap(null, 0));

        Assert.True(update.TrackChanged);
        Assert.Null(update.TrackId);
        Assert.False(update.IsPlaying);
        Assert.Equal(0, update.PositionSeconds);
        Assert.Equal(0, tracker.PositionSecondsAtMonotonic(5_000), 3);
    }

    [Fact]
    public void NoTrack_ReportsNotPlayingZeroPosition()
    {
        var tracker = NewTracker();
        var update = tracker.Update(Snap(null, 0));

        Assert.Null(update.TrackId);
        Assert.False(update.IsPlaying);
        Assert.Equal(0, update.PositionSeconds);
    }

    [Fact]
    public void PositionScale_ConvertsRawUnitsToSeconds()
    {
        var tracker = NewTracker(scale: 0.001);
        _clock.MonotonicMs = 0;
        tracker.Update(new PlaybackSnapshot("t1", 10_000, 0));
        _clock.MonotonicMs = 1_000;

        var update = tracker.Update(new PlaybackSnapshot("t1", 11_000, _clock.MonotonicMs));

        Assert.Equal(11.0, update.PositionSeconds, 3);
        Assert.Equal(12.5, tracker.PositionSecondsAtMonotonic(2_500), 3);
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }
}
