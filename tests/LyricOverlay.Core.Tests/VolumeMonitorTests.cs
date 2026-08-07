using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.Core.Tests;

public sealed class VolumeMonitorTests
{
    private const long GateMs = 200;

    private readonly FakeClock _clock = new();
    private readonly FakeProvider _provider = new();

    private VolumeMonitor NewMonitor() => new(_provider, _clock, GateMs);

    [Fact]
    public void FirstUpdate_ReadsImmediately()
    {
        var monitor = NewMonitor();
        _provider.Next = new VolumeState(0.5, false);
        _clock.MonotonicMs = 1_000;

        var state = monitor.Update();

        Assert.Equal(new VolumeState(0.5, false), state);
        Assert.Equal(1, _provider.ReadCount);
    }

    [Fact]
    public void UpdateWithinGate_KeepsLastReadValue()
    {
        var monitor = NewMonitor();
        _provider.Next = new VolumeState(0.5, false);
        _clock.MonotonicMs = 0;
        Assert.NotNull(monitor.Update());

        _provider.Next = new VolumeState(0.9, false);
        _clock.MonotonicMs = 199;

        Assert.Equal(new VolumeState(0.5, false), monitor.Update());
        Assert.Equal(1, _provider.ReadCount);
    }

    [Fact]
    public void UpdateAtGateElapsed_ReadsAgain()
    {
        var monitor = NewMonitor();
        _provider.Next = new VolumeState(0.5, false);
        _clock.MonotonicMs = 0;
        Assert.NotNull(monitor.Update());

        _provider.Next = new VolumeState(0.9, false);
        _clock.MonotonicMs = 200;

        var state = monitor.Update();

        Assert.Equal(new VolumeState(0.9, false), state);
        Assert.Equal(2, _provider.ReadCount);
    }

    [Fact]
    public void MuteChange_PassesThroughToCurrent()
    {
        var monitor = NewMonitor();
        _provider.Next = new VolumeState(0.5, false);
        _clock.MonotonicMs = 0;
        Assert.NotNull(monitor.Update());

        _provider.Next = new VolumeState(0.5, true);
        _clock.MonotonicMs = 200;

        Assert.Equal(new VolumeState(0.5, true), monitor.Update());
    }

    [Fact]
    public void DeviceLoss_ReturnsNull_HidesElement()
    {
        var monitor = NewMonitor();
        _provider.Next = new VolumeState(0.5, false);
        _clock.MonotonicMs = 0;
        Assert.NotNull(monitor.Update());

        _provider.Next = null;
        _clock.MonotonicMs = 200;

        Assert.Null(monitor.Update());
        Assert.Null(monitor.Current);
    }

    [Fact]
    public void DeviceRecovery_AfterLoss_ShowsAgain()
    {
        var monitor = NewMonitor();
        _provider.Next = null;
        _clock.MonotonicMs = 0;
        Assert.Null(monitor.Update());

        _provider.Next = new VolumeState(0.3, false);
        _clock.MonotonicMs = 200;

        Assert.Equal(new VolumeState(0.3, false), monitor.Update());
    }

    [Fact]
    public void RepeatedDeviceLoss_DoesNotRereadWithinGate()
    {
        var monitor = NewMonitor();
        _provider.Next = new VolumeState(0.5, false);
        _clock.MonotonicMs = 0;
        Assert.NotNull(monitor.Update());

        _provider.Next = null;
        _clock.MonotonicMs = 100;
        Assert.Equal(new VolumeState(0.5, false), monitor.Update());
        Assert.Equal(1, _provider.ReadCount);
    }

    private sealed class FakeProvider : IVolumeProvider
    {
        public VolumeState? Next { get; set; }

        public int ReadCount { get; private set; }

        public VolumeState? Read()
        {
            ReadCount++;
            return Next;
        }
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }
}
