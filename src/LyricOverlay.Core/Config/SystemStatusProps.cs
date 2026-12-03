using System.Text.Json;
using System.Text.Json.Serialization;

namespace LyricOverlay.Core.Config;

/// <summary>One 系统指标 entry of the 系统状态元素. Serialized by name; unknown names are dropped on load.</summary>
public enum MetricKind
{
    Cpu,
    Memory,
    GpuLoad,
    GpuMemory,
    NetDown,
    NetUp,
}

/// <summary>系统状态元素: an ordered row/column of 系统指标 from the built-in source (ADR 0007).</summary>
public sealed class SystemStatusProps : TextProps
{
    public const double MinRefreshMs = 250;
    public const double MaxRefreshMs = 5000;

    [JsonConverter(typeof(MetricKindListConverter))]
    public List<MetricKind> Metrics { get; set; } = new()
    {
        MetricKind.Cpu, MetricKind.Memory, MetricKind.GpuLoad, MetricKind.GpuMemory, MetricKind.NetDown, MetricKind.NetUp,
    };

    /// <summary>HWiNFO 数据源 entries, shown after <see cref="Metrics"/>; only filled while <see cref="SystemStatusConfig.HwinfoEnabled"/> is on.</summary>
    public List<HwinfoMetric> HwinfoMetrics { get; set; } = new();

    public MediaOrientation Orientation { get; set; } = MediaOrientation.Horizontal;
    public bool ShowLabels { get; set; } = true;
    public string LabelColor { get; set; } = "@textSecondary";
    public double Spacing { get; set; } = 16;

    /// <summary>Sampling interval; the monitor uses the shortest among visible 系统状态 elements.</summary>
    public double RefreshMs { get; set; } = 1000;

    // Custom entry labels; empty = default label.
    public string CpuLabel { get; set; } = "";
    public string MemoryLabel { get; set; } = "";
    public string GpuLoadLabel { get; set; } = "";
    public string GpuMemoryLabel { get; set; } = "";
    public string NetDownLabel { get; set; } = "";
    public string NetUpLabel { get; set; } = "";

    public SystemStatusProps()
    {
        FontSize = 18;
    }

    public static string DefaultLabel(MetricKind kind) => kind switch
    {
        MetricKind.Cpu => "CPU",
        MetricKind.Memory => "内存",
        MetricKind.GpuLoad => "GPU",
        MetricKind.GpuMemory => "显存",
        MetricKind.NetDown => "下行",
        MetricKind.NetUp => "上行",
        _ => kind.ToString(),
    };

    public string LabelFor(MetricKind kind)
    {
        var custom = kind switch
        {
            MetricKind.Cpu => CpuLabel,
            MetricKind.Memory => MemoryLabel,
            MetricKind.GpuLoad => GpuLoadLabel,
            MetricKind.GpuMemory => GpuMemoryLabel,
            MetricKind.NetDown => NetDownLabel,
            MetricKind.NetUp => NetUpLabel,
            _ => null,
        };
        return string.IsNullOrWhiteSpace(custom) ? DefaultLabel(kind) : custom;
    }
}

/// <summary>
/// Reads the 系统指标 list by name, case-insensitively, dropping unknown entries (newer kinds,
/// numbers, objects) instead of coercing them to <see cref="MetricKind.Cpu"/>. Order is kept.
/// </summary>
public sealed class MetricKindListConverter : JsonConverter<List<MetricKind>>
{
    public override List<MetricKind>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return new SystemStatusProps().Metrics;
        }

        var list = new List<MetricKind>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var name = reader.GetString();
                if (name is not null && Enum.TryParse<MetricKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind)
                    && !list.Contains(kind))
                {
                    list.Add(kind);
                }
            }
            else
            {
                reader.Skip();
            }
        }

        return list;
    }

    public override void Write(Utf8JsonWriter writer, List<MetricKind> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var kind in value)
        {
            writer.WriteStringValue(kind.ToString());
        }

        writer.WriteEndArray();
    }
}

/// <summary>One HWiNFO 系统指标 entry: the reading whose label matches <see cref="Match"/> (ADR 0007).</summary>
public sealed class HwinfoMetric
{
    /// <summary>Reading label or a case-insensitive substring of it.</summary>
    public string Match { get; set; } = "";

    /// <summary>Entry label; empty = <see cref="Match"/>.</summary>
    public string Label { get; set; } = "";

    public string DisplayLabel() => string.IsNullOrWhiteSpace(Label) ? Match : Label;
}
