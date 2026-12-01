using LyricOverlay.App.Platform;
using LyricOverlay.App.Shell;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.App.Tests;

public class TrayMenuTests
{
    private static TrayMenuState State(bool visible = true, bool editing = false, bool autoStart = false) => new(
        visible,
        editing,
        new[] { ("a", "桌面"), ("b", ""), ("c", "游戏") },
        "c",
        autoStart,
        new HotkeyConfig());

    [Fact]
    public void Build_ContainsAllCommandsInOrder()
    {
        var items = TrayMenu.Build(State());

        var commands = items.Where(i => i.Command is not null).Select(i => i.Command).ToList();
        Assert.Equal(
            new TrayCommand?[] { TrayCommand.ToggleOverlay, TrayCommand.ToggleEditor, TrayCommand.ToggleAutoStart, TrayCommand.OpenConfigFolder, TrayCommand.Exit },
            commands);
        Assert.Equal("退出", items[^1].Header);
        Assert.Equal(2, items.Count(i => i.IsSeparator));
    }

    [Fact]
    public void Build_LayoutSubmenu_ChecksActiveAndFallsBackToId()
    {
        var layouts = TrayMenu.Build(State()).Single(i => i.Children is not null).Children!;

        Assert.Equal(new[] { "桌面", "b", "游戏" }, layouts.Select(l => l.Header));
        Assert.All(layouts, l => Assert.Equal(TrayCommand.SwitchLayout, l.Command));
        Assert.Equal("c", layouts.Single(l => l.IsChecked).Argument);
    }

    [Fact]
    public void Build_ReflectsVisibilityEditingAndAutoStart()
    {
        var shown = TrayMenu.Build(State(visible: true, editing: true, autoStart: true));
        var hidden = TrayMenu.Build(State(visible: false));

        Assert.Equal("隐藏歌词", shown[0].Header);
        Assert.Equal("显示歌词", hidden[0].Header);
        Assert.Equal("完成编辑", shown[1].Header);
        Assert.True(shown[1].IsChecked);
        Assert.True(shown.Single(i => i.Command == TrayCommand.ToggleAutoStart).IsChecked);
        Assert.False(hidden.Single(i => i.Command == TrayCommand.ToggleAutoStart).IsChecked);
    }

    [Fact]
    public void Build_ShowsHotkeyGestures_OmitsEmpty()
    {
        var items = TrayMenu.Build(State() with { Hotkeys = new HotkeyConfig { ToggleEditor = "" } });

        Assert.Equal("Ctrl+Alt+L", items[0].Gesture);
        Assert.Null(items[1].Gesture);
    }

    [Fact]
    public void Glyphs_AreSingleFluentIconCodePoints()
    {
        Assert.All(
            new[] { TrayMenu.GlyphView, TrayMenu.GlyphHide, TrayMenu.GlyphEdit, TrayMenu.GlyphLayout, TrayMenu.GlyphPower, TrayMenu.GlyphFolder, TrayMenu.GlyphExit },
            g => Assert.True(g.Length == 1 && g[0] >= '\uE700'));
    }
}

public class DisplayMonitorTests
{
    private static DisplayInfo Display(string name, double width = 1920, bool primary = true)
        => new(name, new LayoutRect(0, 0, width, 1080), new LayoutRect(0, 0, width, 1040), primary);

    [Fact]
    public void SameDisplays_ComparesByValueAndOrder()
    {
        var a = new[] { Display(@"\\.\DISPLAY1"), Display(@"\\.\DISPLAY2", primary: false) };

        Assert.True(DisplayMonitor.SameDisplays(a, a.ToArray()));
        Assert.False(DisplayMonitor.SameDisplays(a, a.Reverse().ToArray()));
        Assert.False(DisplayMonitor.SameDisplays(a, a.Take(1).ToArray()));
        Assert.False(DisplayMonitor.SameDisplays(a, new[] { Display(@"\\.\DISPLAY1", 2560), a[1] }));
    }

    [Fact]
    public void Refresh_RaisesChangedOnlyWhenListDiffers()
    {
        var current = new[] { Display(@"\\.\DISPLAY1") };
        RunSta(() =>
        {
            using var monitor = new DisplayMonitor(() => current);
            var raised = 0;
            monitor.Changed += (_, _) => raised++;

            Assert.False(monitor.Refresh());
            current = new[] { Display(@"\\.\DISPLAY1", 2560) };
            Assert.True(monitor.Refresh());
            Assert.Equal(1, raised);
            Assert.Equal(2560, monitor.Current[0].Bounds.Width);
        });
    }

    [Fact]
    public void Displays_GetAll_IsNeverEmpty_AndNamesAreNormalized()
    {
        var all = Displays.GetAll();

        Assert.NotEmpty(all);
        Assert.Single(all, d => d.IsPrimary);
        Assert.Equal(@"\\.\DISPLAY1", Displays.NormalizeName("DISPLAY1"));
        Assert.Equal(@"\\.\DISPLAY1", Displays.NormalizeName(@"\\.\DISPLAY1"));
    }

    internal static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new AggregateException(error);
        }
    }
}

public class SingleInstanceTests
{
    [Fact]
    public void SecondAcquire_WakesFirstAndReturnsNull()
    {
        var name = "LyricOverlay.Test." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);
        using var woken = new ManualResetEventSlim();
        first!.Woken += (_, _) => woken.Set();

        // Mutexes are thread-affine and recursive, so acquire from another thread like another process would.
        SingleInstance? second = null;
        var thread = new Thread(() => second = SingleInstance.TryAcquire(name));
        thread.Start();
        thread.Join();

        Assert.Null(second);
        Assert.True(woken.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void AfterDispose_NameCanBeAcquiredAgain()
    {
        var name = "LyricOverlay.Test." + Guid.NewGuid().ToString("N");
        SingleInstance.TryAcquire(name)!.Dispose();

        using var again = SingleInstance.TryAcquire(name);
        Assert.NotNull(again);
    }
}

public class SystemThemeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FluentDictionary_LoadsMenuStyles(bool light)
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var dictionary = SystemTheme.FluentDictionary(light);
            Assert.True(dictionary.Contains(typeof(System.Windows.Controls.MenuItem)) || dictionary.Count > 0);
            var menu = new System.Windows.Controls.ContextMenu();
            menu.Resources.MergedDictionaries.Add(dictionary);
            Assert.NotNull(menu.TryFindResource(typeof(System.Windows.Controls.ContextMenu)));
        });
    }
}
