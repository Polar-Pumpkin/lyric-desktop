using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.SystemStatus;

/// <summary>
/// Gated background sampler over an <see cref="ISystemMetricsSource"/> (ADR 0007). The frame hook
/// calls <see cref="Update"/> once per frame; at most every <see cref="IntervalMs"/> it dispatches one
/// read off the UI thread (never two at once) and always returns the latest finished snapshot, so a
/// slow PDH query never stalls rendering. A throwing source yields <see cref="SystemMetrics.Empty"/>
/// and the next successful read recovers.
/// </summary>
public sealed class SystemMetricsMonitor
{
    public const long DefaultIntervalMs = 1000;
    public const long MinIntervalMs = 250;
    public const long MaxIntervalMs = 5000;

    private readonly ISystemMetricsSource _source;
    private readonly IHwinfoSource? _hwinfo;
    private readonly IClock _clock;
    private readonly Action<Action> _dispatch;
    private readonly CpuUsageCalculator _cpu = new();
    private readonly NetworkRateCalculator _network = new();
    private SystemMetrics _current = SystemMetrics.Empty;
    private long _intervalMs = DefaultIntervalMs;
    private long? _lastStartMs;
    private int _busy;
    private volatile bool _hwinfoEnabled;

    /// <param name="dispatch">Runs one sample; defaults to the thread pool. Tests pass a synchronous runner.</param>
    /// <param name="hwinfo">HWiNFO 数据源, read only while <see cref="HwinfoEnabled"/> is set.</param>
    public SystemMetricsMonitor(ISystemMetricsSource source, IClock clock, Action<Action>? dispatch = null, IHwinfoSource? hwinfo = null)
    {
        _source = source;
        _hwinfo = hwinfo;
        _clock = clock;
        _dispatch = dispatch ?? (work => ThreadPool.UnsafeQueueUserWorkItem(_ => work(), null));
    }

    /// <summary>Sampling interval, clamped to <see cref="MinIntervalMs"/>..<see cref="MaxIntervalMs"/>.</summary>
    public long IntervalMs
    {
        get => _intervalMs;
        set => _intervalMs = Math.Clamp(value, MinIntervalMs, MaxIntervalMs);
    }

    /// <summary>When off the HWiNFO source is never read and <see cref="SystemMetrics.Hwinfo"/> stays null.</summary>
    public bool HwinfoEnabled
    {
        get => _hwinfoEnabled;
        set => _hwinfoEnabled = value;
    }

    /// <summary>The latest finished snapshot.</summary>
    public SystemMetrics Current => Volatile.Read(ref _current);

    /// <summary>
    /// Starts a background read when <paramref name="demand"/> is set, the interval elapsed since the
    /// last start (the first call always starts one) and no read is in flight; returns the latest snapshot.
    /// Without demand nothing is sampled.
    /// </summary>
    public SystemMetrics Update(bool demand = true)
    {
        if (!demand)
        {
            return Current;
        }

        var now = _clock.MonotonicMs;
        if (_lastStartMs is { } last && now - last < _intervalMs)
        {
            return Current;
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            return Current;
        }

        _lastStartMs = now;
        try
        {
            _dispatch(Sample);
        }
        catch
        {
            Volatile.Write(ref _busy, 0);
            throw;
        }

        return Current;
    }

    private void Sample()
    {
        try
        {
            SystemMetrics next;
            try
            {
                var counters = _source.Read();
                var (down, up) = _network.Next(counters.Network, _clock.MonotonicMs);
                next = new SystemMetrics
                {
                    CpuPercent = _cpu.Next(counters.Cpu),
                    MemoryUsedBytes = counters.MemoryUsedBytes,
                    MemoryTotalBytes = counters.MemoryTotalBytes,
                    GpuPercent = counters.GpuPercent,
                    GpuMemoryUsedBytes = counters.GpuMemoryUsedBytes,
                    GpuMemoryTotalBytes = counters.GpuMemoryTotalBytes,
                    NetDownBytesPerSecond = down,
                    NetUpBytesPerSecond = up,
                };
            }
            catch
            {
                _cpu.Reset();
                _network.Reset();
                next = SystemMetrics.Empty;
            }

            if (ReadHwinfo() is { } hwinfo)
            {
                next = next with { Hwinfo = hwinfo };
            }

            Volatile.Write(ref _current, next);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    // Separate from the built-in read so HWiNFO being absent or broken never blanks the built-in 系统指标.
    private IReadOnlyList<HwinfoReading>? ReadHwinfo()
    {
        if (!_hwinfoEnabled || _hwinfo is null)
        {
            return null;
        }

        try
        {
            return _hwinfo.Read();
        }
        catch
        {
            return null;
        }
    }
}
