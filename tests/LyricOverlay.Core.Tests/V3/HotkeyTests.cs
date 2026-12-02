using LyricOverlay.Core.Config;
using Xunit;

namespace LyricOverlay.Core.Tests.V3;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+L", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'L')]
    [InlineData("ctrl + alt + e", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'E')]
    [InlineData("Win+Shift+7", HotkeyModifiers.Win | HotkeyModifiers.Shift, '7')]
    public void TryParse_ReadsModifiersAndKey(string text, HotkeyModifiers modifiers, char key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));

        Assert.Equal(modifiers, gesture.Modifiers);
        Assert.Equal(key, gesture.VirtualKey);
        Assert.True(gesture.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Alt+Nope")]
    [InlineData("Esc")]
    [InlineData("Ctrl+Escape")]
    public void TryParse_RejectsUnknownOrIncomplete(string text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _));
    }

    [Fact]
    public void ToString_IsCanonicalAndRoundTrips()
    {
        Assert.True(HotkeyGesture.TryParse("win+shift+alt+ctrl+f5", out var gesture));

        var text = gesture.ToString();

        Assert.Equal("Ctrl+Alt+Shift+Win+F5", text);
        Assert.True(HotkeyGesture.TryParse(text, out var again));
        Assert.Equal(gesture, again);
    }

    [Theory]
    [InlineData("NumAdd")]
    [InlineData("NumMultiply")]
    [InlineData("NumSubtract")]
    public void NumpadOperatorKeys_RoundTripWithoutPlusAmbiguity(string key)
    {
        Assert.True(HotkeyGesture.TryParse($"Ctrl+{key}", out var gesture));

        Assert.Equal($"Ctrl+{key}", gesture.ToString());
    }

    [Fact]
    public void IsValid_RequiresCtrlAltOrWinExceptFunctionKeys()
    {
        Assert.True(HotkeyGesture.TryParse("L", out var plain));
        Assert.True(HotkeyGesture.TryParse("Shift+L", out var shiftOnly));
        Assert.True(HotkeyGesture.TryParse("F9", out var function));
        Assert.True(HotkeyGesture.TryParse("Win+L", out var win));

        Assert.False(plain.IsValid);
        Assert.False(shiftOnly.IsValid);
        Assert.True(function.IsValid);
        Assert.True(win.IsValid);
    }

    [Fact]
    public void Canonical_NormalisesParsableAndKeepsGarbageTrimmed()
    {
        Assert.Equal("Ctrl+Alt+L", HotkeyGesture.Canonical(" alt+CTRL+l "));
        Assert.Equal("what", HotkeyGesture.Canonical("  what "));
        Assert.Equal("", HotkeyGesture.Canonical(null));
    }

    [Fact]
    public void FindProblems_DefaultsAreClean()
    {
        Assert.Empty(HotkeyBindings.FindProblems(new HotkeyConfig()));
    }

    [Fact]
    public void FindProblems_FlagsEveryActionSharingAGesture()
    {
        var config = new HotkeyConfig { NextLayout = "ctrl+alt+l" };

        var problems = HotkeyBindings.FindProblems(config);

        Assert.Equal(HotkeyProblem.Duplicate, problems[HotkeyAction.ToggleOverlay]);
        Assert.Equal(HotkeyProblem.Duplicate, problems[HotkeyAction.NextLayout]);
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void FindProblems_FlagsUnparsableAndGestureWithoutRequiredModifier()
    {
        var config = new HotkeyConfig { ToggleOverlay = "banana", ToggleEditor = "Shift+E" };

        var problems = HotkeyBindings.FindProblems(config);

        Assert.Equal(HotkeyProblem.Invalid, problems[HotkeyAction.ToggleOverlay]);
        Assert.Equal(HotkeyProblem.Invalid, problems[HotkeyAction.ToggleEditor]);
    }

    [Fact]
    public void FindProblems_EmptyBindingMeansDisabledNotAProblem()
    {
        var config = new HotkeyConfig { ToggleOverlay = "", ToggleEditor = "" };

        Assert.Empty(HotkeyBindings.FindProblems(config));
    }

    [Fact]
    public void SetAndGet_StoreCanonicalText()
    {
        var config = new HotkeyConfig();

        HotkeyBindings.Set(config, HotkeyAction.NextLayout, "shift+win+k");

        Assert.Equal("Shift+Win+K", config.NextLayout);
        Assert.Equal("Shift+Win+K", HotkeyBindings.Get(config, HotkeyAction.NextLayout));
    }

    [Fact]
    public void Normalize_CanonicalisesHotkeysAndKeepsUnparsableText()
    {
        var config = DefaultConfig.Create();
        config.Hotkeys.ToggleOverlay = "alt+ctrl+k";
        config.Hotkeys.ToggleEditor = "banana";

        ConfigNormalizer.Normalize(config);

        Assert.Equal("Ctrl+Alt+K", config.Hotkeys.ToggleOverlay);
        Assert.Equal("banana", config.Hotkeys.ToggleEditor);
    }

    [Fact]
    public void Next_CyclesInListOrderAndWraps()
    {
        var config = DefaultConfig.Create();
        var second = LayoutSchemes.Create(config, "B");
        var third = LayoutSchemes.Create(config, "C");

        Assert.Equal(second.Id, LayoutSchemes.Next(config)!.Id);
        config.ActiveLayoutId = second.Id;
        Assert.Equal(third.Id, LayoutSchemes.Next(config)!.Id);
        config.ActiveLayoutId = third.Id;
        Assert.Equal(config.Layouts[0].Id, LayoutSchemes.Next(config)!.Id);
    }

    [Fact]
    public void Next_IsNullWithASingleLayout()
    {
        var config = DefaultConfig.Create();
        while (config.Layouts.Count > 1)
        {
            config.Layouts.RemoveAt(config.Layouts.Count - 1);
        }

        Assert.Null(LayoutSchemes.Next(config));
    }
}
