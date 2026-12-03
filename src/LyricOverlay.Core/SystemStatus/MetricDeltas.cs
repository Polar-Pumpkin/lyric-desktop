namespace LyricOverlay.Core.SystemStatus;

/// <summary>CPU usage from two consecutive <see cref="CpuTimes"/> samples.</summary>
public sealed class CpuUsageCalculator
{
    private CpuTimes? _last;

    /// <summary>
    /// Usage since the previous sample, 0..100. Null for the first sample, a missing reading,
    /// no elapsed time, or a counter that went backwards (wrap/reset) — the sample becomes the new baseline.
    /// </summary>
    public double? Next(CpuTimes? times)
    {
        var previous = _last;
        _last = times;
        if (times is not { } now || previous is not { } before)
        {
            return null;
        }

        if (now.Idle < before.Idle || now.Kernel < before.Kernel || now.User < before.User)
        {
            return null;
        }

        var idle = now.Idle - before.Idle;
        var total = (now.Kernel - before.Kernel) + (now.User - before.User);
        if (total == 0)
        {
            return null;
        }

        return Math.Clamp((1 - (double)idle / total) * 100, 0, 100);
    }

    public void Reset() => _last = null;
}

/// <summary>Download/upload rates summed over all adapters from two consecutive counter samples.</summary>
public sealed class NetworkRateCalculator
{
    private Dictionary<string, NetworkCounter>? _last;
    private long _lastMs;

    /// <summary>
    /// Bytes per second since the previous sample. Null for the first sample or a missing reading.
    /// Adapters that appeared since the last sample only set a baseline, adapters that disappeared
    /// are ignored, and a counter that went backwards (wrap/reset) contributes nothing this sample.
    /// </summary>
    public (double? Down, double? Up) Next(IReadOnlyList<NetworkCounter>? counters, long nowMs)
    {
        if (counters is null)
        {
            _last = null;
            return (null, null);
        }

        var current = new Dictionary<string, NetworkCounter>(StringComparer.Ordinal);
        foreach (var counter in counters)
        {
            current[counter.Id] = counter;
        }

        var previous = _last;
        var previousMs = _lastMs;
        _last = current;
        _lastMs = nowMs;
        if (previous is null || nowMs <= previousMs)
        {
            return (null, null);
        }

        long down = 0;
        long up = 0;
        foreach (var (id, now) in current)
        {
            if (!previous.TryGetValue(id, out var before))
            {
                continue;
            }

            var received = now.BytesReceived - before.BytesReceived;
            var sent = now.BytesSent - before.BytesSent;
            if (received > 0)
            {
                down += received;
            }

            if (sent > 0)
            {
                up += sent;
            }
        }

        var seconds = (nowMs - previousMs) / 1000.0;
        return (down / seconds, up / seconds);
    }

    public void Reset() => _last = null;
}
