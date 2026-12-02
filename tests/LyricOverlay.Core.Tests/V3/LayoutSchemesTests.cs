using LyricOverlay.Core.Config;
using Xunit;

namespace LyricOverlay.Core.Tests.V3;

public class LayoutSchemesTests
{
    private static AppConfig ThreeLayouts()
    {
        var config = DefaultConfig.Create();
        LayoutSchemes.Create(config, "B");
        LayoutSchemes.Create(config, "C");
        return config;
    }

    [Fact]
    public void Create_AppendsBlankLayoutWithUniqueIdAndName()
    {
        var config = DefaultConfig.Create();

        var first = LayoutSchemes.Create(config);
        var second = LayoutSchemes.Create(config);

        Assert.Equal(3, config.Layouts.Count);
        Assert.Empty(first.Elements);
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(first.Name, second.Name);
        Assert.Equal(DefaultConfig.DefaultLayoutId, config.ActiveLayoutId);
    }

    [Fact]
    public void Duplicate_DeepCopiesAndInsertsAfterSource()
    {
        var config = ThreeLayouts();
        var source = config.Layouts[0];

        var copy = LayoutSchemes.Duplicate(config, source.Id);

        Assert.NotNull(copy);
        Assert.Equal(1, config.Layouts.IndexOf(copy!));
        Assert.NotEqual(source.Id, copy!.Id);
        Assert.Equal($"{source.Name} 副本", copy.Name);
        Assert.Equal(source.Elements.Count, copy.Elements.Count);

        copy.Elements[0].Opacity = 0.25;
        Assert.NotEqual(0.25, source.Elements[0].Opacity);
    }

    [Fact]
    public void Duplicate_UnknownLayout_ReturnsNull()
    {
        var config = DefaultConfig.Create();

        Assert.Null(LayoutSchemes.Duplicate(config, "nope"));
        Assert.Single(config.Layouts);
    }

    [Fact]
    public void Rename_TrimsAndRejectsBlank()
    {
        var config = DefaultConfig.Create();
        var id = config.Layouts[0].Id;

        Assert.False(LayoutSchemes.Rename(config, id, "   "));
        Assert.True(LayoutSchemes.Rename(config, id, "  演唱会  "));
        Assert.Equal("演唱会", config.Layouts[0].Name);
        Assert.False(LayoutSchemes.Rename(config, id, "演唱会"));
        Assert.False(LayoutSchemes.Rename(config, "nope", "x"));
    }

    [Fact]
    public void Delete_LastLayout_IsRefused()
    {
        var config = DefaultConfig.Create();

        Assert.False(LayoutSchemes.Delete(config, config.Layouts[0].Id));
        Assert.Single(config.Layouts);
    }

    [Fact]
    public void Delete_ActiveLayout_ActivatesNeighbourAtSameIndex()
    {
        var config = ThreeLayouts();
        config.ActiveLayoutId = config.Layouts[1].Id;
        var next = config.Layouts[2].Id;

        Assert.True(LayoutSchemes.Delete(config, config.ActiveLayoutId));

        Assert.Equal(2, config.Layouts.Count);
        Assert.Equal(next, config.ActiveLayoutId);
    }

    [Fact]
    public void Delete_ActiveLastInList_ActivatesPrevious()
    {
        var config = ThreeLayouts();
        config.ActiveLayoutId = config.Layouts[2].Id;
        var previous = config.Layouts[1].Id;

        Assert.True(LayoutSchemes.Delete(config, config.ActiveLayoutId));

        Assert.Equal(previous, config.ActiveLayoutId);
    }

    [Fact]
    public void Delete_InactiveLayout_KeepsActive()
    {
        var config = ThreeLayouts();
        var active = config.ActiveLayoutId;

        Assert.True(LayoutSchemes.Delete(config, config.Layouts[2].Id));

        Assert.Equal(active, config.ActiveLayoutId);
    }

    [Fact]
    public void Delete_ClearsVisibilityRulesPointingAtIt()
    {
        var config = ThreeLayouts();
        var doomed = config.Layouts[2].Id;
        config.Visibility.Fullscreen = FullscreenAction.SwitchLayout;
        config.Visibility.FullscreenLayoutId = doomed;
        config.Visibility.Processes.Add(new ProcessRule { ProcessName = "game.exe", Action = ProcessAction.SwitchLayout, LayoutId = doomed });
        config.Visibility.Processes.Add(new ProcessRule { ProcessName = "keep.exe", Action = ProcessAction.SwitchLayout, LayoutId = config.Layouts[1].Id });

        Assert.True(LayoutSchemes.Delete(config, doomed));

        Assert.Equal("", config.Visibility.FullscreenLayoutId);
        Assert.Equal(FullscreenAction.Hide, config.Visibility.Fullscreen);
        Assert.Equal("", config.Visibility.Processes[0].LayoutId);
        Assert.Equal(ProcessAction.Hide, config.Visibility.Processes[0].Action);
        Assert.Equal(ProcessAction.SwitchLayout, config.Visibility.Processes[1].Action);
    }

    [Fact]
    public void Activate_OnlyKnownAndDifferentLayouts()
    {
        var config = ThreeLayouts();
        var other = config.Layouts[1].Id;

        Assert.False(LayoutSchemes.Activate(config, config.ActiveLayoutId));
        Assert.False(LayoutSchemes.Activate(config, "nope"));
        Assert.True(LayoutSchemes.Activate(config, other));
        Assert.Equal(other, config.ActiveLayoutId);
    }
}
