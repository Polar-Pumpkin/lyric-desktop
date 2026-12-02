using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;

namespace LyricOverlay.Core.Tests.V3;

public sealed class GlobalSchemaTests
{
    public static TheoryData<string> Paths()
    {
        var data = new TheoryData<string>();
        foreach (var spec in GlobalSchema.All)
        {
            data.Add(spec.Path);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void EverySpec_ResolvesAgainstAppConfig(string path)
    {
        var spec = GlobalSchema.All.Single(s => s.Path == path);
        var config = new AppConfig();

        Assert.Equal(typeof(AppConfig), spec.RootType);
        Assert.NotNull(spec.ValueType);
        Assert.NotNull(spec.GetValue(config));
    }

    [Fact]
    public void Paths_AreUnique()
    {
        var paths = GlobalSchema.All.Select(s => s.Path).ToList();

        Assert.Equal(paths.Count, paths.Distinct().Count());
    }

    [Fact]
    public void SetValue_WritesNestedConfigProperties()
    {
        var config = new AppConfig();

        Spec("Lyrics.OffsetMs").SetValue(config, 250);
        Spec("Connection.Mode").SetValue(config, ConnectionMode.Mcp);
        Spec("General.AutoStart").SetValue(config, true);
        Spec("Dynamics.Intensity").SetValue(config, 1.5);

        Assert.Equal(250, config.Lyrics.OffsetMs);
        Assert.Equal(ConnectionMode.Mcp, config.Connection.Mode);
        Assert.True(config.General.AutoStart);
        Assert.Equal(1.5, config.Dynamics.Intensity);
    }

    [Fact]
    public void SetValue_CoercesNumbersToThePropertyType()
    {
        var config = new AppConfig();

        Spec("Connection.McpPort").SetValue(config, 20000.0);
        Spec("Lyrics.OffsetMs").SetValue(config, -120.0);

        Assert.Equal(20000, config.Connection.McpPort);
        Assert.Equal(-120, config.Lyrics.OffsetMs);
    }

    [Fact]
    public void GetValue_ReadsWhatWasSet()
    {
        var config = new AppConfig();
        config.General.OutlineThickness = 6;

        Assert.Equal(6.0, Convert.ToDouble(Spec("General.OutlineThickness").GetValue(config)));
    }

    [Fact]
    public void OutOfRangeEdits_AreClampedByTheNormalizer()
    {
        var config = new AppConfig();

        Spec("Connection.McpPort").SetValue(config, 0);
        Spec("Lyrics.OffsetMs").SetValue(config, 999999);
        Spec("Dynamics.Intensity").SetValue(config, 9.0);
        Spec("General.OutlineThickness").SetValue(config, 500);
        ConfigNormalizer.Normalize(config);

        Assert.Equal(18888, config.Connection.McpPort);
        Assert.Equal(60000, config.Lyrics.OffsetMs);
        Assert.Equal(DynamicsConfig.MaxIntensity, config.Dynamics.Intensity);
        Assert.Equal(20, config.General.OutlineThickness);
    }

    [Fact]
    public void SpecBounds_MatchTheNormalizerLimits()
    {
        var offset = Spec("Lyrics.OffsetMs");
        var thickness = Spec("General.OutlineThickness");
        var port = Spec("Connection.McpPort");

        Assert.Equal((-60000d, 60000d), (offset.Min!.Value, offset.Max!.Value));
        Assert.Equal((0d, 20d), (thickness.Min!.Value, thickness.Max!.Value));
        Assert.Equal((1d, 65535d), (port.Min!.Value, port.Max!.Value));
    }

    [Fact]
    public void ElementSpecs_StillDefaultToTheElementRoot()
    {
        var element = ElementCatalog.Create(ElementType.Cover, []);
        var spec = ParamSchema.For(ElementType.Cover).First(s => s.Path == "Frame.Anchor");

        Assert.Equal(typeof(Element), spec.RootType);
        Assert.Equal(element.Frame.Anchor, spec.GetValue(element));
    }

    [Fact]
    public void BuildGlobal_SplitsBasicAndAdvancedByTier()
    {
        var page = InspectorModel.BuildGlobal(new AppConfig());

        Assert.All(page.Basic, f => Assert.Equal(ParamTier.Basic, f.Spec.Tier));
        Assert.All(page.Advanced.SelectMany(g => g.Fields), f => Assert.Equal(ParamTier.Advanced, f.Spec.Tier));
        Assert.Equal(GlobalSchema.All.Count, page.Basic.Count + page.Advanced.Sum(g => g.Fields.Count));
        Assert.Equal(["律动", "通用"], page.Advanced.Select(g => g.Name));
        Assert.All(page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields)), f => Assert.False(f.Mixed));
    }

    [Fact]
    public void BuildGlobal_ReadsValuesFromTheConfig()
    {
        var config = new AppConfig();
        config.Lyrics.OffsetMs = 300;
        config.Connection.Mode = ConnectionMode.LegacyApi;

        var page = InspectorModel.BuildGlobal(config);

        Assert.Equal(300, Convert.ToInt32(page.Basic.Single(f => f.Spec.Path == "Lyrics.OffsetMs").Value));
        Assert.Equal(ConnectionMode.LegacyApi, page.Basic.Single(f => f.Spec.Path == "Connection.Mode").Value);
    }

    [Fact]
    public void BuildGlobal_SearchMatchesLabelAcrossTiers()
    {
        var page = InspectorModel.BuildGlobal(new AppConfig(), "描边");

        var paths = page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields)).Select(f => f.Spec.Path).ToList();
        Assert.Equal(["General.ShowOutline", "General.OutlineColor", "General.OutlineThickness"], paths);
    }

    [Fact]
    public void BuildGlobal_NoMatchIsEmpty()
        => Assert.True(InspectorModel.BuildGlobal(new AppConfig(), "zzz-nothing").IsEmpty);

    private static ParamSpec Spec(string path) => GlobalSchema.All.Single(s => s.Path == path);
}
