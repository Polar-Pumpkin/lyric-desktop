using LyricOverlay.Core.Config;
using LyricOverlay.Core.Theming;
using Xunit;

namespace LyricOverlay.Core.Tests.V3;

public class ThemeEditingTests
{
    [Fact]
    public void SaveAs_CopiesBuiltInIntoAnEditableUserTheme()
    {
        var config = DefaultConfig.Create();

        var copy = ThemeEditing.SaveAs(config, ThemeCatalog.Default);

        Assert.Same(copy, Assert.Single(config.Themes));
        Assert.False(ThemeCatalog.IsBuiltIn(copy.Id));
        Assert.Equal(ThemeCatalog.Default.Tokens, copy.Tokens);
        Assert.NotSame(ThemeCatalog.Default.Tokens, copy.Tokens);
        Assert.NotNull(ThemeEditing.FindUser(config, copy.Id));
    }

    [Fact]
    public void SaveAs_GivesUniqueIdsAndNames()
    {
        var config = DefaultConfig.Create();

        var a = ThemeEditing.SaveAs(config, ThemeCatalog.Default, "夜景");
        var b = ThemeEditing.SaveAs(config, ThemeCatalog.Default, "夜景");

        Assert.NotEqual(a.Id, b.Id);
        Assert.NotEqual(a.Name, b.Name);
    }

    [Fact]
    public void SetToken_EditsUserThemesOnly()
    {
        var config = DefaultConfig.Create();
        var copy = ThemeEditing.SaveAs(config, ThemeCatalog.Default);
        var builtInText = ThemeCatalog.Default.Tokens[Theme.TokenNames.Text];

        Assert.True(ThemeEditing.SetToken(config, copy.Id, Theme.TokenNames.Text, "#FFFF0000"));
        Assert.Equal("#FFFF0000", copy.Tokens[Theme.TokenNames.Text]);

        Assert.False(ThemeEditing.SetToken(config, Theme.DefaultId, Theme.TokenNames.Text, "#FFFF0000"));
        Assert.Equal(builtInText, ThemeCatalog.Default.Tokens[Theme.TokenNames.Text]);

        Assert.False(ThemeEditing.SetToken(config, copy.Id, Theme.TokenNames.Text, "#FFFF0000"));
        Assert.False(ThemeEditing.SetToken(config, copy.Id, Theme.TokenNames.Text, " "));
        Assert.False(ThemeEditing.SetToken(config, copy.Id, "bogus", "#FFFF0000"));
    }

    [Fact]
    public void Rename_UserThemeOnly()
    {
        var config = DefaultConfig.Create();
        var copy = ThemeEditing.SaveAs(config, ThemeCatalog.Default);

        Assert.True(ThemeEditing.Rename(config, copy.Id, " 暖色 "));
        Assert.Equal("暖色", copy.Name);
        Assert.False(ThemeEditing.Rename(config, copy.Id, ""));
        Assert.False(ThemeEditing.Rename(config, Theme.DefaultId, "x"));
    }

    [Fact]
    public void Delete_RevertsLayoutsUsingTheTheme()
    {
        var config = DefaultConfig.Create();
        var copy = ThemeEditing.SaveAs(config, ThemeCatalog.Default);
        Assert.True(ThemeEditing.Assign(config, config.Layouts[0].Id, copy.Id));

        Assert.True(ThemeEditing.Delete(config, copy.Id));

        Assert.Empty(config.Themes);
        Assert.Equal(Theme.DefaultId, config.Layouts[0].ThemeId);
        Assert.False(ThemeEditing.Delete(config, Theme.DefaultId));
    }

    [Fact]
    public void Assign_AcceptsBuiltInAndUserThemes()
    {
        var config = DefaultConfig.Create();
        var layoutId = config.Layouts[0].Id;
        var other = ThemeCatalog.BuiltIn.First(t => t.Id != Theme.DefaultId);
        var copy = ThemeEditing.SaveAs(config, ThemeCatalog.Default);

        Assert.True(ThemeEditing.Assign(config, layoutId, other.Id));
        Assert.Equal(other.Id, config.Layouts[0].ThemeId);
        Assert.False(ThemeEditing.Assign(config, layoutId, other.Id));
        Assert.True(ThemeEditing.Assign(config, layoutId, copy.Id));
        Assert.False(ThemeEditing.Assign(config, layoutId, "nope"));
        Assert.False(ThemeEditing.Assign(config, "nope", copy.Id));
    }
}
