using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Tests.V3;

public class ConfigNormalizerTests
{
    [Fact]
    public void ClampsValuesBySchema()
    {
        var config = DefaultConfig.Create();
        var spectrum = ElementCatalog.Create(ElementType.Spectrum, []);
        var props = (SpectrumProps)spectrum.Props;
        props.BarCount = 9999;
        props.Sensitivity = 0;
        props.Fps = 45;
        props.Smoothing = double.NaN;
        spectrum.Opacity = 3;
        config.Layouts[0].Elements.Add(spectrum);

        ConfigNormalizer.Normalize(config);

        Assert.Equal(SpectrumProps.MaxBarCount, props.BarCount);
        Assert.Equal(0.25, props.Sensitivity);
        Assert.Contains(props.Fps, new[] { 30, 60 });
        Assert.Equal(0.6, props.Smoothing);
        Assert.Equal(1, spectrum.Opacity);
    }

    [Fact]
    public void FillsMissingObjectsAndDefaults()
    {
        var config = new AppConfig
        {
            Layouts = null!,
            Hotkeys = null!,
            Visibility = null!,
            Connection = new ConnectionConfig { McpPort = 0 },
        };

        ConfigNormalizer.Normalize(config);

        Assert.NotEmpty(config.Layouts);
        Assert.Equal(config.Layouts[0].Id, config.ActiveLayoutId);
        Assert.NotNull(config.Hotkeys);
        Assert.NotNull(config.Visibility);
        Assert.Equal(18888, config.Connection.McpPort);
    }

    [Fact]
    public void RepairsNullPropsAndUndefinedEnums()
    {
        var element = new Element
        {
            Id = "k",
            Type = ElementType.Karaoke,
            Props = null!,
            Frame = null!,
        };
        var other = ElementCatalog.Create(ElementType.Lyrics, []);
        ((LyricsProps)other.Props).Secondary = (SecondaryLineMode)77;
        ((LyricsProps)other.Props).Color = null!;
        var layout = new LayoutScheme { Id = "a", Elements = { element, other } };

        ConfigNormalizer.NormalizeLayout(layout);

        Assert.IsType<KaraokeProps>(element.Props);
        Assert.NotNull(element.Frame);
        Assert.Equal(SecondaryLineMode.Translation, ((LyricsProps)other.Props).Secondary);
        Assert.Equal("@text", ((LyricsProps)other.Props).Color);
    }

    [Fact]
    public void DuplicateIdsAreReallocated()
    {
        var a = ElementCatalog.Create(ElementType.Cover, []);
        var b = ElementCatalog.Create(ElementType.Cover, []);
        var layout = new LayoutScheme { Id = "a", Elements = { a, b } };

        ConfigNormalizer.NormalizeLayout(layout);

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void InvalidActiveLayout_FallsBackToFirst()
    {
        var config = DefaultConfig.Create();
        config.ActiveLayoutId = "missing";
        ConfigNormalizer.Normalize(config);
        Assert.Equal(config.Layouts[0].Id, config.ActiveLayoutId);
    }

    [Fact]
    public void EverySchemaPathResolves()
    {
        foreach (var type in ElementCatalog.All)
        {
            var element = ElementCatalog.Create(type, []);
            foreach (var spec in ParamSchema.For(type))
            {
                _ = spec.ValueType;
                _ = spec.GetValue(element);
            }
        }
    }

    // Regression: Props.CpuLabel (string) defaulted to the Number editor, and the inspector
    // crashed with FormatException converting "" to double when a SystemStatus element was added.
    [Fact]
    public void NumericEditorsBindNumericProperties()
    {
        var numeric = new[]
        {
            typeof(double), typeof(float), typeof(int), typeof(long), typeof(short), typeof(byte), typeof(decimal),
        };
        var specs = ElementCatalog.All.SelectMany(ParamSchema.For).Concat(GlobalSchema.All);
        foreach (var spec in specs)
        {
            if (spec.Editor is not (ParamEditor.Number or ParamEditor.Slider))
            {
                continue;
            }

            var type = Nullable.GetUnderlyingType(spec.ValueType) ?? spec.ValueType;
            Assert.True(numeric.Contains(type), $"{spec.Path} uses {spec.Editor} but is {type.Name}");
        }
    }
}
