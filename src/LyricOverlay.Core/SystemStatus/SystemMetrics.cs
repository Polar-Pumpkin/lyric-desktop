namespace LyricOverlay.Core.SystemStatus;

/// <summary>
/// One snapshot of the 系统指标 shown by the 系统状态元素. Every metric is null when it is
/// unavailable (counter missing, first sample of a delta, source failure); the element shows 「—」.
/// </summary>
public sealed record SystemMetrics
{
    public static SystemMetrics Empty { get; } = new();

    /// <summary>Total CPU usage, 0..100.</summary>
    public double? CpuPercent { get; init; }

    public double? MemoryUsedBytes { get; init; }

    public double? MemoryTotalBytes { get; init; }

    /// <summary>Busiest GPU engine usage, 0..100.</summary>
    public double? GpuPercent { get; init; }

    /// <summary>Dedicated video memory in use.</summary>
    public double? GpuMemoryUsedBytes { get; init; }

    /// <summary>Dedicated video memory size; null when the source cannot tell.</summary>
    public double? GpuMemoryTotalBytes { get; init; }

    public double? NetDownBytesPerSecond { get; init; }

    public double? NetUpBytesPerSecond { get; init; }

    /// <summary>HWiNFO readings; null when the HWiNFO 数据源 is off or unavailable.</summary>
    public IReadOnlyList<HwinfoReading>? Hwinfo { get; init; }
}

/// <summary>Cumulative CPU times as reported by <c>GetSystemTimes</c> (kernel time includes idle time).</summary>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);

/// <summary>Cumulative byte counters of one network adapter.</summary>
public readonly record struct NetworkCounter(string Id, long BytesReceived, long BytesSent);

/// <summary>
/// Raw readings from an <see cref="ISystemMetricsSource"/>. Cumulative counters (CPU times,
/// network bytes) are turned into rates by <see cref="SystemMetricsMonitor"/>; null = unavailable.
/// </summary>
public sealed record SystemCounters
{
    public CpuTimes? Cpu { get; init; }

    public double? MemoryUsedBytes { get; init; }

    public double? MemoryTotalBytes { get; init; }

    public double? GpuPercent { get; init; }

    public double? GpuMemoryUsedBytes { get; init; }

    public double? GpuMemoryTotalBytes { get; init; }

    public IReadOnlyList<NetworkCounter>? Network { get; init; }
}

/// <summary>
/// Reads the raw system counters. Called on a background thread by <see cref="SystemMetricsMonitor"/>,
/// never concurrently; may throw, which the monitor reports as all metrics unavailable.
/// </summary>
public interface ISystemMetricsSource
{
    SystemCounters Read();
}
