using System.Text.Json;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Theming;
using Xunit;

namespace LyricOverlay.Core.Tests.V3;

public class LayoutExchangeTests
{
    /// <summary>The layout as JSON with id and name blanked, so two layouts can be compared structurally.</summary>
    private static string Shape(LayoutScheme layout)
    {
        var copy = ConfigSerializer.Clone(layout);
        copy.Id = "";
        copy.Name = "";
        return JsonSerializer.Serialize(copy, ConfigSerializer.Options);
    }

    [Fact]
    public void ExportThenImport_ReproducesTheLayout()
    {
        var source = DefaultConfig.Create();
        source.Layouts[0].Elements[0].Opacity = 0.6;
        source.Layouts[0].Elements[0].Frame.OffsetX = 0.25;
        var json = LayoutExchange.Export(source, source.Layouts[0].Id)!;

        var target = DefaultConfig.Create();
        var imported = LayoutExchange.Import(target, json);

        Assert.Equal(2, target.Layouts.Count);
        Assert.Same(imported, target.Layouts[1]);
        Assert.Equal(Shape(source.Layouts[0]), Shape(imported));
        Assert.NotEqual(target.Layouts[0].Id, imported.Id);
        Assert.NotEqual(target.Layouts[0].Name, imported.Name);
    }

    [Fact]
    public void Export_UnknownLayout_ReturnsNull()
        => Assert.Null(LayoutExchange.Export(DefaultConfig.Create(), "nope"));

    [Fact]
    public void Export_CarriesUserTheme_AndImportRestoresIt()
    {
        var source = DefaultConfig.Create();
        var theme = ThemeEditing.SaveAs(source, ThemeCatalog.Default, "夜景");
        ThemeEditing.SetToken(source, theme.Id, Theme.TokenNames.Accent, "#FF123456");
        ThemeEditing.Assign(source, source.Layouts[0].Id, theme.Id);
        var json = LayoutExchange.Export(source, source.Layouts[0].Id)!;

        var target = DefaultConfig.Create();
        var imported = LayoutExchange.Import(target, json);

        var restored = Assert.Single(target.Themes);
        Assert.Equal(imported.ThemeId, restored.Id);
        Assert.Equal("夜景", restored.Name);
        Assert.Equal("#FF123456", restored.Tokens[Theme.TokenNames.Accent]);
    }

    [Fact]
    public void Import_ReusesAnIdenticalTheme()
    {
        var source = DefaultConfig.Create();
        var theme = ThemeEditing.SaveAs(source, ThemeCatalog.Default, "夜景");
        ThemeEditing.Assign(source, source.Layouts[0].Id, theme.Id);
        var json = LayoutExchange.Export(source, source.Layouts[0].Id)!;

        var target = DefaultConfig.Create();
        target.Themes.Add(theme.Clone());
        var first = LayoutExchange.Import(target, json);
        var second = LayoutExchange.Import(target, json);

        Assert.Single(target.Themes);
        Assert.Equal(theme.Id, first.ThemeId);
        Assert.Equal(theme.Id, second.ThemeId);
    }

    [Fact]
    public void Import_SameThemeIdWithDifferentTokens_GetsNewId()
    {
        var source = DefaultConfig.Create();
        var theme = ThemeEditing.SaveAs(source, ThemeCatalog.Default, "夜景");
        ThemeEditing.Assign(source, source.Layouts[0].Id, theme.Id);
        var json = LayoutExchange.Export(source, source.Layouts[0].Id)!;

        var target = DefaultConfig.Create();
        var local = theme.Clone();
        local.Tokens[Theme.TokenNames.Text] = "#FF00FF00";
        target.Themes.Add(local);
        var imported = LayoutExchange.Import(target, json);

        Assert.Equal(2, target.Themes.Count);
        Assert.NotEqual(local.Id, imported.ThemeId);
        Assert.Equal("#FF00FF00", local.Tokens[Theme.TokenNames.Text]);
        Assert.Contains(target.Themes, t => t.Id == imported.ThemeId);
    }

    [Fact]
    public void Import_BuiltInTheme_IsReferencedNotCopied()
    {
        var source = DefaultConfig.Create();
        var builtIn = ThemeCatalog.BuiltIn.First(t => t.Id != Theme.DefaultId);
        ThemeEditing.Assign(source, source.Layouts[0].Id, builtIn.Id);
        var json = LayoutExchange.Export(source, source.Layouts[0].Id)!;

        var target = DefaultConfig.Create();
        var imported = LayoutExchange.Import(target, json);

        Assert.Empty(target.Themes);
        Assert.Equal(builtIn.Id, imported.ThemeId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"Version\":3}")]
    [InlineData("{\"Format\":\"lyriclayout\",\"Version\":1}")]
    [InlineData("{\"Format\":\"lyriclayout\",\"Version\":99,\"Layout\":{}}")]
    public void Import_InvalidFile_ThrowsAndLeavesConfigUntouched(string json)
    {
        var config = DefaultConfig.Create();

        Assert.Throws<LayoutImportException>(() => LayoutExchange.Import(config, json));

        Assert.Single(config.Layouts);
        Assert.Empty(config.Themes);
    }

    [Fact]
    public void Import_RepairsOutOfRangeValues()
    {
        var json = "{\"Format\":\"lyriclayout\",\"Version\":1,\"Layout\":{\"Id\":\"x\",\"Name\":\"\",\"DesignHeight\":-5}}";
        var config = DefaultConfig.Create();

        var imported = LayoutExchange.Import(config, json);

        Assert.True(imported.DesignHeight > 0);
        Assert.False(string.IsNullOrWhiteSpace(imported.Name));
        Assert.Equal(Theme.DefaultId, imported.ThemeId);
    }
}
