using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using LyricOverlay.Core.SystemStatus;

namespace LyricOverlay.App.Platform;

/// <summary>
/// Built-in 系统指标 source (ADR 0007): <c>GetSystemTimes</c> for CPU, <c>GlobalMemoryStatusEx</c> for memory,
/// PDH <c>GPU Engine</c> / <c>GPU Adapter Memory</c> counters for GPU load and dedicated video memory, and
/// <see cref="NetworkInterface.GetIPStatistics"/> for network bytes. Any missing counter is reported as null.
/// Called by <see cref="SystemMetricsMonitor"/> on a background thread, never concurrently.
/// </summary>
public sealed class BuiltinSystemMetricsSource : ISystemMetricsSource, IDisposable
{
    private const string GpuEngineCounter = @"\GPU Engine(*)\Utilization Percentage";
    private const string GpuMemoryCounter = @"\GPU Adapter Memory(*)\Dedicated Usage";
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhFmtNoCap100 = 0x00008000;
    private const uint PdhMoreData = 0x800007D2;
    private const uint ErrorSuccess = 0;
    private const uint PdhCStatusValidData = 0;
    private const uint PdhCStatusNewData = 1;

    private readonly object _gate = new();
    private IntPtr _query;
    private IntPtr _engine;
    private IntPtr _memory;
    private bool _pdhFailed;
    private bool _disposed;

    public SystemCounters Read()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return new SystemCounters();
            }

            var (gpu, vram) = ReadGpu();
            var (used, total) = ReadMemory();
            return new SystemCounters
            {
                Cpu = ReadCpu(),
                MemoryUsedBytes = used,
                MemoryTotalBytes = total,
                GpuPercent = gpu,
                GpuMemoryUsedBytes = vram,
                GpuMemoryTotalBytes = null,
                Network = ReadNetwork(),
            };
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseQuery();
        }
    }

    private static CpuTimes? ReadCpu()
        => GetSystemTimes(out var idle, out var kernel, out var user)
            ? new CpuTimes((ulong)idle, (ulong)kernel, (ulong)user)
            : null;

    private static (double? Used, double? Total) ReadMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0)
        {
            return (null, null);
        }

        return ((double)(status.TotalPhys - status.AvailPhys), status.TotalPhys);
    }

    private static IReadOnlyList<NetworkCounter>? ReadNetwork()
    {
        try
        {
            var list = new List<NetworkCounter>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel
                    || adapter.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }

                var stats = adapter.GetIPStatistics();
                list.Add(new NetworkCounter(adapter.Id, stats.BytesReceived, stats.BytesSent));
            }

            return list;
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    private (double? Load, double? Memory) ReadGpu()
    {
        if (_pdhFailed)
        {
            return (null, null);
        }

        if (_query == IntPtr.Zero && !OpenQuery())
        {
            _pdhFailed = true;
            return (null, null);
        }

        if (PdhCollectQueryData(_query) != ErrorSuccess)
        {
            return (null, null);
        }

        double? load = null;
        if (_engine != IntPtr.Zero)
        {
            // Task-manager style: sum every process on one engine, then take the busiest engine.
            var perEngine = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var (name, value) in ReadArray(_engine))
            {
                var start = name.IndexOf("luid_", StringComparison.Ordinal);
                if (start < 0)
                {
                    continue;
                }

                var key = name[start..];
                perEngine[key] = perEngine.GetValueOrDefault(key) + value;
            }

            if (perEngine.Count > 0)
            {
                load = Math.Clamp(perEngine.Values.Max(), 0, 100);
            }
        }

        double? memory = null;
        if (_memory != IntPtr.Zero)
        {
            // Several adapters (iGPU + dGPU): show the one using the most dedicated memory.
            foreach (var (_, value) in ReadArray(_memory))
            {
                memory = Math.Max(memory ?? 0, value);
            }
        }

        return (load, memory);
    }

    private bool OpenQuery()
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out _query) != ErrorSuccess)
        {
            _query = IntPtr.Zero;
            return false;
        }

        if (PdhAddEnglishCounterW(_query, GpuEngineCounter, IntPtr.Zero, out _engine) != ErrorSuccess)
        {
            _engine = IntPtr.Zero;
        }

        if (PdhAddEnglishCounterW(_query, GpuMemoryCounter, IntPtr.Zero, out _memory) != ErrorSuccess)
        {
            _memory = IntPtr.Zero;
        }

        if (_engine == IntPtr.Zero && _memory == IntPtr.Zero)
        {
            CloseQuery();
            return false;
        }

        return true;
    }

    private void CloseQuery()
    {
        if (_query != IntPtr.Zero)
        {
            PdhCloseQuery(_query);
        }

        _query = IntPtr.Zero;
        _engine = IntPtr.Zero;
        _memory = IntPtr.Zero;
    }

    private static List<(string Name, double Value)> ReadArray(IntPtr counter)
    {
        const uint format = PdhFmtDouble | PdhFmtNoCap100;
        var result = new List<(string, double)>();

        // Instances can appear between the size query and the read: retry a few times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            uint size = 0;
            var status = PdhGetFormattedCounterArrayW(counter, format, ref size, out _, IntPtr.Zero);
            if (status != PdhMoreData || size == 0)
            {
                return result;
            }

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                status = PdhGetFormattedCounterArrayW(counter, format, ref size, out var count, buffer);
                if (status == PdhMoreData)
                {
                    continue;
                }

                if (status != ErrorSuccess)
                {
                    return result;
                }

                var itemSize = Marshal.SizeOf<FmtCounterValueItem>();
                for (var i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<FmtCounterValueItem>(buffer + (i * itemSize));
                    if (item.Value.CStatus is PdhCStatusValidData or PdhCStatusNewData
                        && double.IsFinite(item.Value.DoubleValue))
                    {
                        result.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.DoubleValue));
                    }
                }

                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FmtCounterValueItem
    {
        public IntPtr Name;
        public FmtCounterValue Value;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
