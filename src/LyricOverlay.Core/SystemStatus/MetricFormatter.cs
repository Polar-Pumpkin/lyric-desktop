using System.Globalization;
using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.SystemStatus;

/// <summary>Display text of one 系统指标 value; 「—」 whenever the value is unavailable or invalid.</summary>
public static class MetricFormatter
{
    public const string Missing = "—";

    private const double Kb = 1024;
    private const double Mb = 1024 * 1024;
    private const double Gb = 1024d * 1024 * 1024;

    public static string Format(MetricKind kind, SystemMetrics metrics) => kind switch
    {
        MetricKind.Cpu => Percent(metrics.CpuPercent),
        MetricKind.Memory => Memory(metrics.MemoryUsedBytes, metrics.MemoryTotalBytes),
        MetricKind.GpuLoad => Percent(metrics.GpuPercent),
        MetricKind.GpuMemory => Memory(metrics.GpuMemoryUsedBytes, metrics.GpuMemoryTotalBytes),
        MetricKind.NetDown => Rate(metrics.NetDownBytesPerSecond),
        MetricKind.NetUp => Rate(metrics.NetUpBytesPerSecond),
        _ => Missing,
    };

    /// <summary>"37%", clamped to 0..100.</summary>
    public static string Percent(double? value)
        => Valid(value, out var v)
            ? Invariant($"{Math.Round(Math.Clamp(v, 0, 100), MidpointRounding.AwayFromZero):0}%")
            : Missing;

    /// <summary>"9.8/31.9 GB 31%" with a known total, "2.1 GB" without.</summary>
    public static string Memory(double? usedBytes, double? totalBytes)
    {
        if (!Valid(usedBytes, out var used))
        {
            return Missing;
        }

        if (Valid(totalBytes, out var total) && total > 0)
        {
            var percent = Math.Round(Math.Clamp(used / total * 100, 0, 100), MidpointRounding.AwayFromZero);
            return Invariant($"{used / Gb:0.0}/{total / Gb:0.0} GB {percent:0}%");
        }

        return Invariant($"{used / Gb:0.0} GB");
    }

    /// <summary>"512 KB/s" below 1 MB/s, then "3.4 MB/s", and "120 MB/s" from 100 MB/s.</summary>
    public static string Rate(double? bytesPerSecond)
    {
        if (!Valid(bytesPerSecond, out var rate))
        {
            return Missing;
        }

        var kb = Math.Round(rate / Kb, MidpointRounding.AwayFromZero);
        if (kb < 1024)
        {
            return Invariant($"{kb:0} KB/s");
        }

        var mb = rate / Mb;
        return mb < 99.95 ? Invariant($"{mb:0.0} MB/s") : Invariant($"{mb:0} MB/s");
    }

    /// <summary>"65 °C", "1.2 V", "1250 RPM", "37%": one decimal below 100, none from 100, plus the unit.</summary>
    public static string Hwinfo(HwinfoReading? reading)
    {
        if (reading is null || !double.IsFinite(reading.Value))
        {
            return Missing;
        }

        var value = Math.Abs(reading.Value) >= 100
            ? Invariant($"{reading.Value:0}")
            : Invariant($"{reading.Value:0.#}");
        if (value == "-0")
        {
            value = "0";
        }

        var unit = reading.Unit.Trim();
        return unit.Length == 0 ? value : unit == "%" ? value + unit : $"{value} {unit}";
    }

    private static bool Valid(double? value, out double result)
    {
        result = value ?? 0;
        return value is { } v && double.IsFinite(v) && v >= 0;
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
