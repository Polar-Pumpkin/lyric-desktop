using LyricOverlay.Core.Config;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.Core.Tests.V3;

public sealed class ThemingTests
{
    private static Theme User(string id, params (string Key, string Value)[] tokens) => new()
    {
        Id = id,
        Name = id,
        Tokens = tokens.ToDictionary(t => t.Key, t => t.Value, StringComparer.OrdinalIgnoreCase),
    };

    [Fact]
    public void Resolve_TokenFromTheme()
    {
        var theme = new ResolvedTheme(User("u", ("text", "#FF112233")));
        Assert.Equal("#FF112233", theme.Resolve("@text"));
        Assert.Equal("#FF112233", theme.Resolve("@TEXT"));
    }

    [Fact]
    public void Resolve_MissingTokenFallsBackToDefaultTheme()
    {
        var theme = new ResolvedTheme(User("u"));
        Assert.Equal(ThemeCatalog.Default.Tokens["accent"], theme.Resolve("@accent"));
    }

    [Fact]
    public void Resolve_UnknownToken_UsesFallbackNeverTokenText()
    {
        var theme = new ResolvedTheme(ThemeCatalog.Default);
        Assert.Equal("#FFFFFFFF", theme.Resolve("@nope", "#FFFFFFFF"));
        Assert.Equal("", theme.Resolve("@nope"));
    }

    [Fact]
    public void Resolve_TokenPointingToToken_IsNotFollowed()
    {
        var theme = new ResolvedTheme(User("u", ("text", "@accent")));
        Assert.Equal(ThemeCatalog.Default.Tokens["text"], theme.Resolve("@text"));
    }

    [Theory]
    [InlineData("#80FF0000")]
    [InlineData("Consolas")]
    [InlineData("@")]
    public void Resolve_LiteralPassesThrough(string literal)
        => Assert.Equal(literal, new ResolvedTheme(ThemeCatalog.Default).Resolve(literal));

    [Fact]
    public void BuiltIns_FourThemes_AllTokensDefined()
    {
        Assert.Equal(4, ThemeCatalog.BuiltIn.Count);
        Assert.Equal(4, ThemeCatalog.BuiltIn.Select(t => t.Id).Distinct().Count());
        foreach (var theme in ThemeCatalog.BuiltIn)
        {
            foreach (var token in Theme.TokenNames.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(theme.Tokens.GetValueOrDefault(token)), $"{theme.Id}.{token}");
            }
        }
    }

    [Fact]
    public void Find_UserThemeCannotShadowBuiltIn_UnknownIdIsDefault()
    {
        var users = new[] { User("default", ("text", "#FF000000")), User("mine", ("text", "#FF010203")) };
        Assert.Same(ThemeCatalog.Default, ThemeCatalog.Find("default", users));
        Assert.Equal("mine", ThemeCatalog.Find("MINE", users).Id);
        Assert.Same(ThemeCatalog.Default, ThemeCatalog.Find("gone", users));
        Assert.Equal(5, ThemeCatalog.All(users).Count);
    }

    [Fact]
    public void SwitchingTheme_ChangesTokenColors_KeepsLiterals()
    {
        var karaoke = new Element { Type = ElementType.Karaoke, Props = new KaraokeProps() };
        var props = (KaraokeProps)karaoke.Props;
        props.RemainingColor = "#80FF0000";

        var config = new AppConfig();
        var layout = new LayoutScheme { ThemeId = Theme.DefaultId };

        var before = ThemeCatalog.Resolve(config, layout);
        layout.ThemeId = "neon";
        var after = ThemeCatalog.Resolve(config, layout);

        Assert.NotEqual(before.Resolve(props.FillColor), after.Resolve(props.FillColor));
        Assert.Equal("#80FF0000", before.Resolve(props.RemainingColor));
        Assert.Equal("#80FF0000", after.Resolve(props.RemainingColor));
    }
}

public sealed class StylePresetTests
{
    [Fact]
    public void EveryType_HasTwoToThreePresets_WithUniqueIds()
    {
        foreach (var type in new[]
        {
            ElementType.Cover, ElementType.TitleArtist, ElementType.Lyrics, ElementType.Karaoke,
            ElementType.Progress, ElementType.Volume, ElementType.Spectrum,
        })
        {
            Assert.InRange(StylePresets.For(type).Count, 2, 3);
        }

        Assert.Equal(StylePresets.All.Count, StylePresets.All.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void EveryPresetPath_ExistsInSchema_AndApplies()
    {
        foreach (var preset in StylePresets.All)
        {
            var element = ElementCatalog.Create(preset.Type, Array.Empty<string>());
            var applied = preset.Apply(element);
            Assert.Equal(preset.Values.Count, applied.Count);

            foreach (var spec in ParamSchema.For(preset.Type).Where(s => preset.Values.ContainsKey(s.Path)))
            {
                if (spec.GetValue(element) is IConvertible c and not Enum and not bool and not string)
                {
                    var v = c.ToDouble(System.Globalization.CultureInfo.InvariantCulture);
                    Assert.InRange(v, spec.Min ?? double.MinValue, spec.Max ?? double.MaxValue);
                }
            }
        }
    }

    [Fact]
    public void Apply_OnlyChangesCoveredParameters()
    {
        var element = ElementCatalog.Create(ElementType.Karaoke, Array.Empty<string>());
        element.Name = "我的卡拉";
        element.Frame.OffsetX = 0.12;
        element.Frame.Width = 777;
        var props = (KaraokeProps)element.Props;
        props.FillColor = "#FF123456";
        props.Italic = true;

        var preset = StylePresets.All.Single(p => p.Id == "karaoke-stage");
        var specs = ParamSchema.For(ElementType.Karaoke);
        var before = specs.ToDictionary(s => s.Path, s => s.GetValue(element));

        preset.Apply(element);

        foreach (var spec in specs)
        {
            var now = spec.GetValue(element);
            if (preset.Values.TryGetValue(spec.Path, out var expected))
            {
                Assert.Equal(Convert.ToString(expected), Convert.ToString(now));
            }
            else
            {
                Assert.Equal(before[spec.Path], now);
            }
        }

        Assert.Equal("我的卡拉", element.Name);
        Assert.Equal(777, element.Frame.Width);
    }

    [Fact]
    public void Apply_PartsAreCopied_NotShared()
    {
        var preset = StylePresets.All.Single(p => p.Id == "progress-ring");
        var a = ElementCatalog.Create(ElementType.Progress, Array.Empty<string>());
        var b = ElementCatalog.Create(ElementType.Progress, Array.Empty<string>());
        preset.Apply(a);
        preset.Apply(b);

        var partsA = ((ProgressProps)a.Props).Parts;
        partsA[0].Placement = PartPlacement.Left;
        Assert.Equal(PartPlacement.Center, ((ProgressProps)b.Props).Parts[0].Placement);
    }

    [Fact]
    public void Apply_WrongType_DoesNothing()
    {
        var element = ElementCatalog.Create(ElementType.Cover, Array.Empty<string>());
        Assert.Empty(StylePresets.All.Single(p => p.Id == "spectrum-fine").Apply(element));
    }
}
