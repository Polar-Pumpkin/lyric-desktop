using System.Globalization;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.Core.Tests.V3;

public class ClockTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly DateTime Now = new(2026, 12, 3, 7, 5, 9);

    [Theory]
    [InlineData(ClockFormat.H24, "07:05")]
    [InlineData(ClockFormat.H24Seconds, "07:05:09")]
    [InlineData(ClockFormat.H12, "7:05 AM")]
    public void Presets_FormatTime(ClockFormat format, string expected)
    {
        var text = ClockFormatter.Format(Now, format, null, showDate: false, null, Inv);

        Assert.Equal(expected, text.Time);
        Assert.Null(text.Date);
    }

    [Theory]
    [InlineData(0, 5, "12:05 AM")]
    [InlineData(12, 0, "12:00 PM")]
    [InlineData(19, 5, "7:05 PM")]
    public void H12_HandlesAmPm(int hour, int minute, string expected)
    {
        var text = ClockFormatter.Format(new DateTime(2026, 12, 3, hour, minute, 0), ClockFormat.H12, null, false, null, Inv);
        Assert.Equal(expected, text.Time);
    }

    [Fact]
    public void Custom_UsesPattern()
    {
        var text = ClockFormatter.Format(Now, ClockFormat.Custom, "HH.mm.ss", false, null, Inv);
        Assert.Equal("07.05.09", text.Time);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("%")]
    public void Custom_InvalidPattern_FallsBackTo24h(string? pattern)
    {
        var text = ClockFormatter.Format(Now, ClockFormat.Custom, pattern, false, null, Inv);
        Assert.Equal("07:05", text.Time);
    }

    [Fact]
    public void ShowDate_UsesDateFormat()
    {
        var text = ClockFormatter.Format(Now, ClockFormat.H24, null, true, "yyyy/MM/dd", Inv);
        Assert.Equal("2026/12/03", text.Date);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("%")]
    public void ShowDate_InvalidFormat_FallsBackToDefault(string? dateFormat)
    {
        var text = ClockFormatter.Format(Now, ClockFormat.H24, null, true, dateFormat, Inv);
        Assert.Equal("2026-12-03 Thu", text.Date);
    }

    [Fact]
    public void CatalogCreate_ProducesClockDefaults()
    {
        var element = ElementCatalog.Create(ElementType.Clock, []);

        var props = Assert.IsType<ClockProps>(element.Props);
        Assert.Equal(ClockFormat.H24, props.Format);
        Assert.Equal(40, props.FontSize);
        Assert.Equal(ClockFormatter.DefaultDateFormat, props.DateFormat);
        Assert.Equal(Anchor.TopLeft, element.Frame.Anchor);
    }

    [Fact]
    public void Normalizer_RepairsClockProps()
    {
        var element = ElementCatalog.Create(ElementType.Clock, []);
        var props = (ClockProps)element.Props;
        props.Format = (ClockFormat)99;
        props.CustomFormat = null!;
        props.DateScale = 9;

        ConfigNormalizer.NormalizeElement(element);

        Assert.Equal(ClockFormat.H24, props.Format);
        Assert.Equal("HH:mm", props.CustomFormat);
        Assert.Equal(1.5, props.DateScale);
    }

    [Fact]
    public void UnknownFormatInJson_FallsBackTo24h()
    {
        var config = DefaultConfig.Create();
        config.Layouts[0].Elements.Add(ElementCatalog.Create(ElementType.Clock, []));
        var json = ConfigSerializer.Serialize(config).Replace("\"Format\": \"H24\"", "\"Format\": \"Sundial\"");
        Assert.Contains("Sundial", json);

        var back = ConfigSerializer.Deserialize(json);

        var clock = Assert.IsType<ClockProps>(back.Layouts[0].Elements.Single(e => e.Type == ElementType.Clock).Props);
        Assert.Equal(ClockFormat.H24, clock.Format);
    }

    [Fact]
    public void ClockProps_RoundTrip()
    {
        var config = DefaultConfig.Create();
        var element = ElementCatalog.Create(ElementType.Clock, []);
        var props = (ClockProps)element.Props;
        props.Format = ClockFormat.Custom;
        props.CustomFormat = "HH:mm:ss";
        props.ShowDate = true;
        props.DateScale = 0.75;
        config.Layouts[0].Elements.Add(element);

        var back = ConfigSerializer.Deserialize(ConfigSerializer.Serialize(config));

        var clock = Assert.IsType<ClockProps>(back.Layouts[0].Elements.Single(e => e.Type == ElementType.Clock).Props);
        Assert.Equal(ClockFormat.Custom, clock.Format);
        Assert.Equal("HH:mm:ss", clock.CustomFormat);
        Assert.True(clock.ShowDate);
        Assert.Equal(0.75, clock.DateScale);
    }
}
