using LyricOverlay.App.Platform;

namespace LyricOverlay.App.Tests;

/// <summary>
/// Regression tests for the capture-loop session lifecycle, driven through the
/// <see cref="WasapiLoopbackSource.RunCaptureLoopForTests"/> seam with substitute
/// sessions — no WASAPI involved. The failed-reopen case is the crash signature of
/// LyricOverlay.App.exe.58668.dmp: device changed, reopen found no usable device,
/// and the loop's finally disposed the null session, killing the process with an
/// unhandled NullReferenceException after 3.7 days of uptime.
/// </summary>
public sealed class WasapiLoopbackSourceTests
{
    private sealed class FakeSession : ICaptureSession
    {
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }

    [Fact]
    public void ReopenFails_AfterDeviceChange_ShutsDownCleanly()
    {
        var session = new FakeSession();
        var source = new WasapiLoopbackSource
        {
            // The session dies immediately (device changed); the reopen finds no device.
            RunSessionOverride = _ => { },
            OpenDeviceOverride = () => null,
        };

        source.RunCaptureLoopForTests(session);

        Assert.False(source.IsRunning);
        Assert.Null(source.Latest);
        Assert.Equal(1, session.DisposeCount);
    }

    [Fact]
    public void ReopenSucceeds_AfterDeviceChange_ContinuesOnNewSession()
    {
        var first = new FakeSession();
        var second = new FakeSession();
        var runs = 0;
        var source = new WasapiLoopbackSource();
        source.OpenDeviceOverride = () => second;
        source.RunSessionOverride = _ => { if (++runs == 2) source.Stop(); };

        source.RunCaptureLoopForTests(first);

        Assert.Equal(2, runs);
        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(1, second.DisposeCount);
        Assert.False(source.IsRunning);
    }

    [Fact]
    public void ReopenThrows_ShutsDownWithoutKillingTheLoop()
    {
        var session = new FakeSession();
        var source = new WasapiLoopbackSource
        {
            RunSessionOverride = _ => { },
            OpenDeviceOverride = () => throw new InvalidOperationException("device vanished mid-open"),
        };

        // Must not escape: an exception out of CaptureLoop would terminate the process.
        source.RunCaptureLoopForTests(session);

        Assert.False(source.IsRunning);
        Assert.Null(source.Latest);
    }

    [Fact]
    public void StopRequested_DuringRun_DisposesSessionOnce()
    {
        var session = new FakeSession();
        var source = new WasapiLoopbackSource();
        source.RunSessionOverride = _ => source.Stop();

        source.RunCaptureLoopForTests(session);

        Assert.Equal(1, session.DisposeCount);
        Assert.False(source.IsRunning);
    }
}
