using System.Buffers.Binary;
using System.Text;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.SystemStatus;

namespace LyricOverlay.Core.Tests.V3;

public class HwinfoTests
{
    // ---- 解析 ----

    [Fact]
    public void Parse_ReadsSensorsAndReadings()
    {
        var buffer = Build(
            ["CPU [#0]: AMD Ryzen", "GPU [#0]: RTX"],
            [(0, "CPU (Tctl/Tdie)", "°C", 61.5), (0, "CPU Package Power", "W", 45.2), (1, "GPU Temperature", "°C", 55), (1, "GPU Fan1", "RPM", 1200)]);

        var readings = HwinfoParser.Parse(buffer);

        Assert.NotNull(readings);
        Assert.Equal(4, readings.Count);
        Assert.Equal(new HwinfoReading("CPU [#0]: AMD Ryzen", "CPU (Tctl/Tdie)", "°C", 61.5), readings[0]);
        Assert.Equal(new HwinfoReading("GPU [#0]: RTX", "GPU Fan1", "RPM", 1200), readings[3]);
    }

    [Fact]
    public void Parse_UserLabelWinsOverOriginal()
    {
        var buffer = Build(["CPU"], [(0, "Original", "W", 1)], userLabel: "Renamed");

        Assert.Equal("Renamed", HwinfoParser.Parse(buffer)![0].Label);
    }

    [Fact]
    public void Parse_BadSignatureIsNull()
    {
        var buffer = Build(["CPU"], [(0, "Temp", "°C", 50)]);
        buffer[0] = (byte)'X';

        Assert.Null(HwinfoParser.Parse(buffer));
    }

    [Fact]
    public void Parse_TruncatedBufferIsNull()
    {
        var buffer = Build(["CPU"], [(0, "Temp", "°C", 50), (0, "Power", "W", 20)]);

        Assert.Null(HwinfoParser.Parse(buffer.AsSpan(0, buffer.Length - 1)));
        Assert.Null(HwinfoParser.Parse(buffer.AsSpan(0, HwinfoParser.HeaderSize - 1)));
        Assert.Null(HwinfoParser.Parse(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Parse_EmptyTablesAreAnEmptyList()
    {
        Assert.Empty(HwinfoParser.Parse(Build([], []))!);
    }

    // ---- 匹配 ----

    private static readonly HwinfoReading[] Readings =
    [
        new("CPU", "CPU Core #1 Temperature", "°C", 60),
        new("CPU", "CPU Package", "°C", 65),
        new("GPU", "GPU Temperature", "°C", 50),
    ];

    [Fact]
    public void Find_IsCaseInsensitiveSubstring()
        => Assert.Equal("GPU Temperature", HwinfoParser.Find(Readings, "gpu temp")?.Label);

    [Fact]
    public void Find_ExactLabelBeatsEarlierSubstring()
        => Assert.Equal("CPU Package", HwinfoParser.Find(Readings, "cpu package")?.Label);

    [Theory]
    [InlineData("fan")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void Find_NoMatchIsNull(string? match) => Assert.Null(HwinfoParser.Find(Readings, match));

    [Fact]
    public void Find_UnavailableIsNull() => Assert.Null(HwinfoParser.Find(null, "CPU"));

    [Fact]
    public void Hwinfo_FormatsWithUnitAndMissing()
    {
        Assert.Equal(MetricFormatter.Missing, MetricFormatter.Hwinfo(null));
        Assert.Contains("°C", MetricFormatter.Hwinfo(Readings[0]));
    }

    // ---- 采样 ----

    [Fact]
    public void Monitor_DisabledNeverReadsHwinfo()
    {
        var hwinfo = new FakeHwinfo { Readings = Readings };
        var monitor = new SystemMetricsMonitor(new NullSource(), new FakeClock(), work => work(), hwinfo);

        Assert.Null(monitor.Update().Hwinfo);
        Assert.Equal(0, hwinfo.Reads);
    }

    [Fact]
    public void Monitor_RecoversWhenHwinfoBecomesAvailable()
    {
        var clock = new FakeClock();
        var hwinfo = new FakeHwinfo();
        var monitor = new SystemMetricsMonitor(new NullSource(), clock, work => work(), hwinfo) { HwinfoEnabled = true };

        Assert.Null(monitor.Update().Hwinfo);

        hwinfo.Readings = Readings;
        clock.MonotonicMs = 1000;
        Assert.Same(Readings, monitor.Update().Hwinfo);

        hwinfo.Throw = true;
        clock.MonotonicMs = 2000;
        var snapshot = monitor.Update();
        Assert.Null(snapshot.Hwinfo);
        Assert.Equal(40, snapshot.GpuPercent);
        Assert.Equal(3, hwinfo.Reads);
    }

    private const int SensorSize = HwinfoParser.SensorElementSize;
    private const int ReadingSize = HwinfoParser.ReadingElementSize;

    private static byte[] Build(string[] sensors, (int Sensor, string Label, string Unit, double Value)[] readings, string? userLabel = null)
    {
        var sensorOffset = HwinfoParser.HeaderSize;
        var readingOffset = sensorOffset + sensors.Length * SensorSize;
        var buffer = new byte[readingOffset + readings.Length * ReadingSize];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, HwinfoParser.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)sensorOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], SensorSize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], (uint)sensors.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[32..], (uint)readingOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(span[36..], ReadingSize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[40..], (uint)readings.Length);

        for (var i = 0; i < sensors.Length; i++)
        {
            Text(span.Slice(sensorOffset + i * SensorSize + 8, 128), sensors[i]);
        }

        for (var i = 0; i < readings.Length; i++)
        {
            var element = span.Slice(readingOffset + i * ReadingSize, ReadingSize);
            var (sensor, label, unit, value) = readings[i];
            BinaryPrimitives.WriteUInt32LittleEndian(element[4..], (uint)sensor);
            Text(element.Slice(12, 128), label);
            if (userLabel is not null)
            {
                Text(element.Slice(140, 128), userLabel);
            }

            Text(element.Slice(268, 16), unit);
            BinaryPrimitives.WriteDoubleLittleEndian(element[284..], value);
        }

        return buffer;
    }

    private static void Text(Span<byte> target, string text) => Encoding.Latin1.GetBytes(text, target);

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }

    private sealed class NullSource : ISystemMetricsSource
    {
        public SystemCounters Read() => new() { GpuPercent = 40 };
    }

    private sealed class FakeHwinfo : IHwinfoSource
    {
        public IReadOnlyList<HwinfoReading>? Readings { get; set; }

        public bool Throw { get; set; }

        public int Reads { get; private set; }

        public IReadOnlyList<HwinfoReading>? Read()
        {
            Reads++;
            return Throw ? throw new InvalidOperationException("mapping failed") : Readings;
        }
    }
}
