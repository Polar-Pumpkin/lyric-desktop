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
        Assert.True(update.TrackChanged);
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
        tracker.Update(Snap("t1", 10));

        Assert.Equal(10, tracker.PositionSecondsAtMonotonic(5_000), 3);
    }

    [Fact]
    public void MovementAfterPause_ResumesPlaying()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 3_000;

        var update = tracker.Update(Snap("t1", 10.5));

        Assert.False(update.TrackChanged);
        Assert.Equal(10.5, update.PositionSeconds);
    }

    [Fact]
    public void PositionMovingBackwards_RebaselinesFromNewPosition()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 100));
        _clock.MonotonicMs = 1_000;
        tracker.Update(Snap("t1", 60));
        _clock.MonotonicMs = 3_000;

        Assert.Equal(62, tracker.PositionSecondsAtMonotonic(3_000), 3);
    }

    [Fact]
    public void LargeForwardJump_RebaselinesFromNewPosition()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;
        tracker.Update(Snap("t1", 90));
        _clock.MonotonicMs = 2_000;

        Assert.Equal(91, tracker.PositionSecondsAtMonotonic(2_000), 3);
    }

    [Fact]
    public void NormalPlayback_ExtrapolatesFromBaseline()
    {
        var tracker = NewTracker();
        _clock.MonotonicMs = 0;
        tracker.Update(Snap("t1", 10));
        _clock.MonotonicMs = 1_000;
        tracker.Update(Snap("t1", 11));
        _clock.MonotonicMs = 2_000;

        Assert.Equal(12, tracker.PositionSecondsAtMonotonic(2_000), 3);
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
        Assert.Equal(0, update.PositionSeconds);
        Assert.Equal(0, tracker.PositionSecondsAtMonotonic(5_000), 3);
    }

    [Fact]
    public void NoTrack_ReportsZeroPosition()
    {
        var tracker = NewTracker();
        var update = tracker.Update(Snap(null, 0));

        Assert.Null(update.TrackId);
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
