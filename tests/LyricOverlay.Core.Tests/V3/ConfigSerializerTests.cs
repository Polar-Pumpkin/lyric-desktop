using System.Text.Json;
using System.Text.Json.Nodes;
using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Tests.V3;

public class ConfigSerializerTests
{
    [Fact]
    public void AllElementTypes_RoundTrip()
    {
        var config = DefaultConfig.Create();
        var layout = config.Layouts[0];
        layout.Elements.Clear();
        var ids = new List<string>();
        foreach (var type in ElementCatalog.All)
        {
            var e = ElementCatalog.Create(type, ids);
            ids.Add(e.Id);
            layout.Elements.Add(e);
        }

        ((KaraokeProps)layout.Elements.Single(e => e.Type == ElementType.Karaoke).Props).FillColor = "#FF112233";
        ((SpectrumProps)layout.Elements.Single(e => e.Type == ElementType.Spectrum).Props).BarCount = 99;
        var progress = (ProgressProps)layout.Elements.Single(e => e.Type == ElementType.Progress).Props;
        progress.Parts = [new Part(PartKind.Percent, PartPlacement.Right)];

        var json = ConfigSerializer.Serialize(config);
        var back = ConfigSerializer.Deserialize(json);

        Assert.Equal(json, ConfigSerializer.Serialize(back));
        var backLayout = back.Layouts[0];
        Assert.Equal(ElementCatalog.All.Count, backLayout.Elements.Count);
        foreach (var e in backLayout.Elements)
        {
            Assert.IsType(ElementCatalog.PropsType(e.Type), e.Props);
        }

        Assert.Equal("#FF112233", ((KaraokeProps)backLayout.Elements.Single(e => e.Type == ElementType.Karaoke).Props).FillColor);
        Assert.Equal(99, ((SpectrumProps)backLayout.Elements.Single(e => e.Type == ElementType.Spectrum).Props).BarCount);
        var parts = ((ProgressProps)backLayout.Elements.Single(e => e.Type == ElementType.Progress).Props).Parts;
        Assert.Equal(PartKind.Percent, Assert.Single(parts).Kind);
    }

    [Fact]
    public void UnknownElementType_IsPreservedVerbatim()
    {
        const string json = """
        { "Version": 3, "ActiveLayoutId": "a",
          "Layouts": [ { "Id": "a", "Name": "A", "Elements": [
            { "Id": "x-1", "Type": "Hologram", "Name": "n", "Props": { "Beam": 42 }, "Extra": [1, 2] } ] } ] }
        """;

        var config = ConfigSerializer.Deserialize(json);
        var element = Assert.Single(config.Layouts[0].Elements);
        Assert.Equal(ElementType.Unknown, element.Type);

        element.Frame.OffsetX = 0.25;
        var obj = JsonNode.Parse(ConfigSerializer.Serialize(config))!["Layouts"]![0]!["Elements"]![0]!.AsObject();
        Assert.Equal("Hologram", (string?)obj["Type"]);
        Assert.Equal(42, (int?)obj["Props"]!["Beam"]);
        Assert.Equal(2, obj["Extra"]!.AsArray().Count);
        Assert.Equal(0.25, (double?)obj["Frame"]!["OffsetX"]);
    }

    [Fact]
    public void UnknownEnumValues_FallBackToDefault()
    {
        const string json = """
        { "Version": 3, "Layouts": [ { "Id": "a", "Elements": [
            { "Id": "k", "Type": "karaoke", "Frame": { "Anchor": "Sideways" }, "Props": { "Sweep": "Diagonal", "FontSize": 30 } } ] } ] }
        """;

        var element = ConfigSerializer.Deserialize(json).Layouts[0].Elements[0];
        Assert.Equal(ElementType.Karaoke, element.Type);
        Assert.Equal(Anchor.Center, element.Frame.Anchor);
        var props = Assert.IsType<KaraokeProps>(element.Props);
        Assert.Equal(SweepDirection.Auto, props.Sweep);
        Assert.Equal(30, props.FontSize);
    }

    [Fact]
    public void MalformedJson_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => ConfigSerializer.Deserialize("{ \"Layouts\": [ "));
    }

    [Fact]
    public void CloneElement_IsDeep()
    {
        var e = ElementCatalog.Create(ElementType.Volume, []);
        var clone = ConfigSerializer.CloneElement(e);
        ((VolumeProps)clone.Props).Parts.Clear();
        clone.Frame.Width = 1;
        Assert.NotEmpty(((VolumeProps)e.Props).Parts);
        Assert.NotEqual(1, e.Frame.Width);
    }
}
