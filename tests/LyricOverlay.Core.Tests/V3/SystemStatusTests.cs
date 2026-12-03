using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.SystemStatus;

namespace LyricOverlay.Core.Tests.V3;

public class SystemStatusTests
{
    private const double Kb = 1024;
    private const double Mb = 1024 * 1024;
    private const double Gb = 1024d * 1024 * 1024;

    // ---- 格式化 ----

    [Theory]
    [InlineData(37.4, "37%")]
    [InlineData(37.5, "38%")]
    [InlineData(0.0, "0%")]
    [InlineData(150.0, "100%")]
    [InlineData(-1.0, MetricFormatter.Missing)]
    [InlineData(double.NaN, MetricFormatter.Missing)]
    [InlineData(double.PositiveInfinity, MetricFormatter.Missing)]
    public void Percent_RoundsAndClamps(double value, string expected)
        => Assert.Equal(expected, MetricFormatter.Percent(value));

    [Fact]
    public void Percent_NullIsMissing() => Assert.Equal(MetricFormatter.Missing, MetricFormatter.Percent(null));

    [Fact]
    public void Memory_WithAndWithoutTotal()
    {
        Assert.Equal("10.0/40.0 GB 25%", MetricFormatter.Memory(10 * Gb, 40 * Gb));
        Assert.Equal("2.0 GB", MetricFormatter.Memory(2 * Gb, null));
        Assert.Equal("2.0 GB", MetricFormatter.Memory(2 * Gb, 0));
        Assert.Equal("50.0/40.0 GB 100%", MetricFormatter.Memory(50 * Gb, 40 * Gb));
        Assert.Equal(MetricFormatter.Missing, MetricFormatter.Memory(null, 40 * Gb));
        Assert.Equal(MetricFormatter.Missing, MetricFormatter.Memory(double.NaN, 40 * Gb));
    }

    [Theory]
    [InlineData(0.0, "0 KB/s")]
    [InlineData(512 * Kb, "512 KB/s")]
    [InlineData(1023.6 * Kb, "1.0 MB/s")]
    [InlineData(3.4 * Mb, "3.4 MB/s")]
    [InlineData(120 * Mb, "120 MB/s")]
    [InlineData(-5.0, MetricFormatter.Missing)]
    public void Rate_PicksUnit(double value, string expected)
        => Assert.Equal(expected, MetricFormatter.Rate(value));

    [Fact]
    public void Format_EmptySnapshotIsMissingForEveryKind()
    {
        foreach (var kind in Enum.GetValues<MetricKind>())
        {
            Assert.Equal(MetricFormatter.Missing, MetricFormatter.Format(kind, SystemMetrics.Empty));
        }
    }

    [Fact]
    public void Format_RoutesEachKind()
    {
        var metrics = new SystemMetrics
        {
            CpuPercent = 12,
            MemoryUsedBytes = 10 * Gb,
            MemoryTotalBytes = 40 * Gb,
            GpuPercent = 80,
            GpuMemoryUsedBytes = 2 * Gb,
            NetDownBytesPerSecond = 3.4 * Mb,
            NetUpBytesPerSecond = 512 * Kb,
        };

        Assert.Equal("12%", MetricFormatter.Format(MetricKind.Cpu, metrics));
        Assert.Equal("10.0/40.0 GB 25%", MetricFormatter.Format(MetricKind.Memory, metrics));
        Assert.Equal("80%", MetricFormatter.Format(MetricKind.GpuLoad, metrics));
        Assert.Equal("2.0 GB", MetricFormatter.Format(MetricKind.GpuMemory, metrics));
        Assert.Equal("3.4 MB/s", MetricFormatter.Format(MetricKind.NetDown, metrics));
        Assert.Equal("512 KB/s", MetricFormatter.Format(MetricKind.NetUp, metrics));
        Assert.Equal(MetricFormatter.Missing, MetricFormatter.Format((MetricKind)42, metrics));
    }

    // ---- 增量计算 ----

    [Fact]
    public void Cpu_FirstSampleIsNullThenUsesDelta()
    {
        var cpu = new CpuUsageCalculator();

        Assert.Null(cpu.Next(new CpuTimes(100, 200, 100)));
        // idle +25 of total (kernel incl. idle +50, user +50) = 100 → 75% busy.
        Assert.Equal(75, cpu.Next(new CpuTimes(125, 250, 150))!.Value, 6);
    }

    [Fact]
    public void Cpu_BackwardsMissingOrIdleCountersAreNullAndRebase()
    {
        var cpu = new CpuUsageCalculator();
        cpu.Next(new CpuTimes(100, 200, 100));

        Assert.Null(cpu.Next(new CpuTimes(50, 100, 50)));
        Assert.Equal(50, cpu.Next(new CpuTimes(100, 200, 50))!.Value, 6);
        Assert.Null(cpu.Next(new CpuTimes(100, 200, 50)));
        Assert.Null(cpu.Next(null));
        Assert.Null(cpu.Next(new CpuTimes(200, 300, 100)));
    }

    [Fact]
    public void Network_SumsAdaptersPerSecond()
    {
        var net = new NetworkRateCalculator();

        Assert.Equal((null, null), net.Next([new("a", 1000, 1000), new("b", 0, 0)], 0));
        var (down, up) = net.Next([new("a", 3048, 2024), new("b", 2048, 0)], 2000);

        Assert.Equal(2048, down!.Value, 6);
        Assert.Equal(512, up!.Value, 6);
    }

    [Fact]
    public void Network_NewAdaptersOnlyBaselineAndResetsContributeNothing()
    {
        var net = new NetworkRateCalculator();
        net.Next([new("a", 5000, 5000)], 0);

        var (down, up) = net.Next([new("a", 100, 6000), new("new", 9999, 9999)], 1000);
        Assert.Equal(0, down!.Value, 6);
        Assert.Equal(1000, up!.Value, 6);

        var (nextDown, _) = net.Next([new("new", 10999, 9999)], 2000);
        Assert.Equal(1000, nextDown!.Value, 6);
    }

    [Fact]
    public void Network_MissingReadingOrNoElapsedTimeIsNull()
    {
        var net = new NetworkRateCalculator();
        net.Next([new("a", 0, 0)], 1000);

        Assert.Equal((null, null), net.Next([new("a", 10, 10)], 1000));
        Assert.Equal((null, null), net.Next(null, 2000));
        Assert.Equal((null, null), net.Next([new("a", 20, 20)], 3000));
    }

    // ---- 采样监视器 ----

    [Fact]
    public void Monitor_SamplesImmediatelyThenOncePerInterval()
    {
        var clock = new FakeClock();
        var source = new FakeSource();
        var monitor = new SystemMetricsMonitor(source, clock, work => work());

        var first = monitor.Update();
        Assert.Equal(1, source.Reads);
        Assert.Null(first.CpuPercent);
        Assert.Equal(8 * Gb, first.MemoryUsedBytes);

        clock.MonotonicMs = 999;
        monitor.Update();
        Assert.Equal(1, source.Reads);

        clock.MonotonicMs = 1000;
        var second = monitor.Update();
        Assert.Equal(2, source.Reads);
        Assert.NotNull(second.CpuPercent);
        Assert.NotNull(second.NetDownBytesPerSecond);
        Assert.Same(second, monitor.Current);
    }

    [Fact]
    public void Monitor_WithoutDemandDoesNotSample()
    {
        var source = new FakeSource();
        var monitor = new SystemMetricsMonitor(source, new FakeClock(), work => work());

        Assert.Same(SystemMetrics.Empty, monitor.Update(demand: false));
        Assert.Equal(0, source.Reads);
    }

    [Fact]
    public void Monitor_NeverStartsASecondReadWhileOneIsInFlight()
    {
        var clock = new FakeClock();
        var source = new FakeSource();
        var pending = new List<Action>();
        var monitor = new SystemMetricsMonitor(source, clock, pending.Add);

        monitor.Update();
        clock.MonotonicMs = 5000;
        monitor.Update();
        Assert.Single(pending);

        pending[0]();
        clock.MonotonicMs = 10000;
        monitor.Update();
        Assert.Equal(2, pending.Count);
    }

    [Fact]
    public void Monitor_ThrowingSourceYieldsEmptyAndRecovers()
    {
        var clock = new FakeClock();
        var source = new FakeSource();
        var monitor = new SystemMetricsMonitor(source, clock, work => work());
        monitor.Update();

        source.Throw = true;
        clock.MonotonicMs = 1000;
        Assert.Same(SystemMetrics.Empty, monitor.Update());

        source.Throw = false;
        clock.MonotonicMs = 2000;
        var recovered = monitor.Update();
        Assert.Equal(8 * Gb, recovered.MemoryUsedBytes);
        // Delta baselines were reset by the failure: rates need one more sample.
        Assert.Null(recovered.CpuPercent);

        clock.MonotonicMs = 3000;
        Assert.NotNull(monitor.Update().CpuPercent);
    }

    [Theory]
    [InlineData(10, SystemMetricsMonitor.MinIntervalMs)]
    [InlineData(2000, 2000)]
    [InlineData(60000, SystemMetricsMonitor.MaxIntervalMs)]
    public void Monitor_ClampsInterval(long value, long expected)
    {
        var monitor = new SystemMetricsMonitor(new FakeSource(), new FakeClock(), work => work()) { IntervalMs = value };
        Assert.Equal(expected, monitor.IntervalMs);
    }

    // ---- 渲染需求 ----

    [Fact]
    public void Demand_VisibleStatusElementNeedsMetricsEvenWhileEditing()
    {
        var layout = Layout(Status(1000));

        foreach (var editing in new[] { false, true })
        {
            var demand = RenderDemand.For(layout, new DynamicsConfig(), editing, true);
            Assert.True(demand.Metrics);
            Assert.Equal(1000, demand.MetricsIntervalMs);
        }
    }

    [Fact]
    public void Demand_UsesShortestClampedInterval()
    {
        Assert.Equal(500, RenderDemand.For(Layout(Status(2000), Status(500)), new DynamicsConfig(), false, true).MetricsIntervalMs);
        Assert.Equal(SystemStatusProps.MinRefreshMs, RenderDemand.For(Layout(Status(10)), new DynamicsConfig(), false, true).MetricsIntervalMs);
        Assert.Equal(SystemStatusProps.MaxRefreshMs, RenderDemand.For(Layout(Status(99999)), new DynamicsConfig(), false, true).MetricsIntervalMs);
    }

    [Fact]
    public void Demand_HiddenEmptyOrNoStatusElementNeedsNoMetrics()
    {
        var hidden = Status(1000);
        hidden.Visible = false;
        var empty = Status(1000);
        ((SystemStatusProps)empty.Props).Metrics = [];

        foreach (var layout in new[] { Layout(hidden), Layout(empty), Layout() })
        {
            var demand = RenderDemand.For(layout, new DynamicsConfig(), false, true);
            Assert.False(demand.Metrics);
            Assert.Equal(0, demand.MetricsIntervalMs);
        }

        Assert.Equal(default, RenderDemand.For(Layout(Status(1000)), new DynamicsConfig(), false, false));
    }

    // ---- 标签 ----

    [Fact]
    public void LabelFor_UsesCustomLabelOrDefault()
    {
        var props = new SystemStatusProps { CpuLabel = "处理器", NetUpLabel = "  " };

        Assert.Equal("处理器", props.LabelFor(MetricKind.Cpu));
        Assert.Equal("上行", props.LabelFor(MetricKind.NetUp));
        Assert.Equal("显存", props.LabelFor(MetricKind.GpuMemory));
    }

    // ---- 配置往返与规范化 ----

    [Fact]
    public void Config_RoundTrips()
    {
        var config = DefaultConfig.Create();
        var element = ElementCatalog.Create(ElementType.SystemStatus, config.Layouts[0].Elements.Select(e => e.Id));
        var props = (SystemStatusProps)element.Props;
        props.Metrics = [MetricKind.NetUp, MetricKind.Cpu];
        props.Orientation = MediaOrientation.Vertical;
        props.ShowLabels = false;
        props.RefreshMs = 2000;
        props.Spacing = 8;
        props.CpuLabel = "处理器";
        config.Layouts[0].Elements.Add(element);

        var json = ConfigSerializer.Serialize(config);
        var back = ConfigSerializer.Deserialize(json);

        Assert.Equal(json, ConfigSerializer.Serialize(back));
        Assert.Contains("\"NetUp\"", json);
        var backProps = Assert.IsType<SystemStatusProps>(back.Layouts[0].Elements.Single(e => e.Id == element.Id).Props);
        Assert.Equal([MetricKind.NetUp, MetricKind.Cpu], backProps.Metrics);
        Assert.Equal(MediaOrientation.Vertical, backProps.Orientation);
        Assert.False(backProps.ShowLabels);
        Assert.Equal(2000, backProps.RefreshMs);
        Assert.Equal(8, backProps.Spacing);
        Assert.Equal("处理器", backProps.CpuLabel);
    }

    [Fact]
    public void UnknownMetricKinds_AreDroppedOnLoad()
    {
        const string json = """
        { "Version": 3, "Layouts": [ { "Id": "a", "Elements": [
            { "Id": "s", "Type": "SystemStatus",
              "Props": { "Metrics": [ "netup", "Fan", 3, "42", { "x": 1 }, null, "Cpu", "cpu" ] } } ] } ] }
        """;

        var config = ConfigSerializer.Deserialize(json);
        ConfigNormalizer.Normalize(config);

        var props = Assert.IsType<SystemStatusProps>(config.Layouts.SelectMany(l => l.Elements).Single(e => e.Id == "s").Props);
        Assert.Equal([MetricKind.NetUp, MetricKind.Cpu], props.Metrics);
    }

    [Fact]
    public void NonArrayMetrics_FallBackToDefaults()
    {
        const string json = """
        { "Version": 3, "Layouts": [ { "Id": "a", "Elements": [
            { "Id": "s", "Type": "SystemStatus", "Props": { "Metrics": "Cpu" } },
            { "Id": "t", "Type": "SystemStatus", "Props": { "Metrics": null } } ] } ] }
        """;

        var config = ConfigSerializer.Deserialize(json);
        ConfigNormalizer.Normalize(config);

        var defaults = new SystemStatusProps().Metrics;
        var elements = config.Layouts.SelectMany(l => l.Elements).ToList();
        Assert.Equal(defaults, ((SystemStatusProps)elements.Single(e => e.Id == "s").Props).Metrics);
        Assert.Equal(defaults, ((SystemStatusProps)elements.Single(e => e.Id == "t").Props).Metrics);
    }

    [Fact]
    public void Normalizer_ClampsAndDropsUndefinedKinds()
    {
        var element = ElementCatalog.Create(ElementType.SystemStatus, []);
        var props = (SystemStatusProps)element.Props;
        props.Metrics = [MetricKind.Memory, (MetricKind)42, MetricKind.Memory, MetricKind.Cpu];
        props.RefreshMs = 10;
        props.Spacing = 500;

        ConfigNormalizer.NormalizeElement(element);

        Assert.Equal([MetricKind.Memory, MetricKind.Cpu], props.Metrics);
        Assert.Equal(SystemStatusProps.MinRefreshMs, props.RefreshMs);
        Assert.Equal(200, props.Spacing);

        props.RefreshMs = double.NaN;
        props.Spacing = double.NaN;
        ConfigNormalizer.NormalizeElement(element);
        Assert.Equal(1000, props.RefreshMs);
        Assert.Equal(16, props.Spacing);
    }

    [Fact]
    public void CloneElement_CopiesMetricList()
    {
        var element = ElementCatalog.Create(ElementType.SystemStatus, []);
        var clone = ConfigSerializer.CloneElement(element);

        ((SystemStatusProps)element.Props).Metrics.Add(MetricKind.Cpu);

        Assert.Equal(6, ((SystemStatusProps)clone.Props).Metrics.Count);
    }

    // ---- helpers ----

    private static LayoutScheme Layout(params Element[] elements)
    {
        var layout = new LayoutScheme { Id = "l" };
        layout.Elements.AddRange(elements);
        return layout;
    }

    private static Element Status(double refreshMs)
    {
        var props = (SystemStatusProps)ElementCatalog.CreateProps(ElementType.SystemStatus);
        props.RefreshMs = refreshMs;
        return new Element { Type = ElementType.SystemStatus, Visible = true, Props = props };
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }

    private sealed class FakeSource : ISystemMetricsSource
    {
        public int Reads { get; private set; }

        public bool Throw { get; set; }

        public SystemCounters Read()
        {
            Reads++;
            if (Throw)
            {
                throw new InvalidOperationException("PDH failed");
            }

            var n = (ulong)Reads;
            return new SystemCounters
            {
                Cpu = new CpuTimes(100 * n, 200 * n, 100 * n),
                MemoryUsedBytes = 8 * Gb,
                MemoryTotalBytes = 32 * Gb,
                GpuPercent = 40,
                Network = [new NetworkCounter("eth", 1_000_000L * Reads, 100_000L * Reads)],
            };
        }
    }
}
