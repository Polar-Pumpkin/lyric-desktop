using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using LyricOverlay.App.Editor;
using LyricOverlay.App.Shell;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Theming;
using Xunit;

namespace LyricOverlay.App.Tests;

/// <summary>
/// Global hotkeys: real <c>RegisterHotKey</c> registration (with gestures nobody else uses), conflict reporting,
/// and the recorder on the inspector's global page.
/// </summary>
public class HotkeyServiceTests
{
    // Unusual gestures so the tests never collide with the user's running app or other programs.
    private static HotkeyConfig Rare() => new()
    {
        ToggleOverlay = "Ctrl+Alt+Shift+Win+F21",
        ToggleEditor = "Ctrl+Alt+Shift+Win+F22",
        NextLayout = "Ctrl+Alt+Shift+Win+F23",
        ToggleClickThroughHover = "",
    };

    [Fact]
    public void Apply_RegistersValidGesturesWithoutProblems()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var service = new HotkeyService();

            Assert.Empty(service.Apply(Rare()));
            Assert.Empty(service.Problems);
        });
    }

    [Fact]
    public void Apply_ReportsGestureTakenByAnotherRegistrationAsInUse()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var first = new HotkeyService();
            using var second = new HotkeyService();
            first.Apply(Rare());

            var problems = second.Apply(Rare());

            Assert.Equal(HotkeyProblem.InUse, problems[HotkeyAction.ToggleOverlay]);
            Assert.Equal(HotkeyProblem.InUse, problems[HotkeyAction.NextLayout]);
            Assert.False(problems.ContainsKey(HotkeyAction.ToggleClickThroughHover));
        });
    }

    [Fact]
    public void Dispose_AndSuspend_ReleaseTheGestures()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var other = new HotkeyService();
            using (var first = new HotkeyService())
            {
                first.Apply(Rare());
                first.SetSuspended(true, Rare());
                Assert.Empty(other.Apply(Rare()));
                other.SetSuspended(true, Rare());
                first.SetSuspended(false, Rare());
                Assert.Empty(first.Problems);
            }

            Assert.Empty(other.Apply(Rare()));
        });
    }

    [Fact]
    public void Apply_ReportsInvalidAndDuplicateWithoutRegistering()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var service = new HotkeyService();
            var config = Rare();
            config.ToggleEditor = "banana";
            config.NextLayout = config.ToggleOverlay;

            var problems = service.Apply(config);

            Assert.Equal(HotkeyProblem.Invalid, problems[HotkeyAction.ToggleEditor]);
            Assert.Equal(HotkeyProblem.Duplicate, problems[HotkeyAction.ToggleOverlay]);
            Assert.Equal(HotkeyProblem.Duplicate, problems[HotkeyAction.NextLayout]);
        });
    }

    [Fact]
    public void Pressed_FiresOnlyForRegisteredActions()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var service = new HotkeyService();
            var pressed = new List<HotkeyAction>();
            service.Pressed += (_, action) => pressed.Add(action);
            service.Apply(Rare());

            service.Simulate(HotkeyAction.NextLayout);
            service.Simulate(HotkeyAction.ToggleClickThroughHover);

            Assert.Equal([HotkeyAction.NextLayout], pressed);
        });
    }
}

public class HotkeySettingsPanelTests
{
    private sealed class FakeBridge
    {
        public HotkeyConfig Config { get; } = new();

        public List<bool> Recording { get; } = new();

        public int Applies { get; private set; }

        public Dictionary<HotkeyAction, HotkeyProblem> InUse { get; } = new();

        public HotkeyBridge Bridge => new(
            () => Problems(),
            () =>
            {
                Applies++;
                return Problems();
            },
            Recording.Add);

        private IReadOnlyDictionary<HotkeyAction, HotkeyProblem> Problems()
        {
            var result = new Dictionary<HotkeyAction, HotkeyProblem>(HotkeyBindings.FindProblems(Config));
            foreach (var (action, problem) in InUse)
            {
                result.TryAdd(action, problem);
            }

            return result;
        }
    }

    [Fact]
    public void Shows_CurrentGestures()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var fake = new FakeBridge();
            var panel = new HotkeySettingsPanel(fake.Config, fake.Bridge);

            Assert.Equal("Ctrl+Alt+L", panel.KeyBox(HotkeyAction.ToggleOverlay).Content);
            Assert.Equal(HotkeyProblem.None, panel.ProblemOf(HotkeyAction.ToggleOverlay));
        });
    }

    [Fact]
    public void Recording_SuspendsHotkeys_AndSavesTheNewGesture()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var fake = new FakeBridge();
            var panel = new HotkeySettingsPanel(fake.Config, fake.Bridge);

            panel.BeginRecording(HotkeyAction.NextLayout);
            Assert.Equal(HotkeyAction.NextLayout, panel.Recording);
            Assert.True(panel.HandleKey(Key.LeftCtrl, ModifierKeys.Control));
            Assert.True(panel.HandleKey(Key.K, ModifierKeys.Control | ModifierKeys.Shift));

            Assert.Null(panel.Recording);
            Assert.Equal("Ctrl+Shift+K", fake.Config.NextLayout);
            Assert.Equal("Ctrl+Shift+K", panel.KeyBox(HotkeyAction.NextLayout).Content);
            Assert.Equal([true, false], fake.Recording);
            Assert.Equal(1, fake.Applies);
        });
    }

    [Fact]
    public void Recording_RejectsGestureWithoutRequiredModifier_AndEscCancels()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var fake = new FakeBridge();
            var panel = new HotkeySettingsPanel(fake.Config, fake.Bridge);
            panel.BeginRecording(HotkeyAction.ToggleEditor);

            Assert.True(panel.HandleKey(Key.E, ModifierKeys.Shift));
            Assert.Equal(HotkeyAction.ToggleEditor, panel.Recording);

            Assert.True(panel.HandleKey(Key.Escape, ModifierKeys.None));
            Assert.Null(panel.Recording);
            Assert.Equal("Ctrl+Alt+E", fake.Config.ToggleEditor);
            Assert.Equal(0, fake.Applies);
            Assert.Equal([true, false], fake.Recording);
        });
    }

    [Fact]
    public void HandleKey_IgnoresKeysWhenNotRecording()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var fake = new FakeBridge();
            var panel = new HotkeySettingsPanel(fake.Config, fake.Bridge);

            Assert.False(panel.HandleKey(Key.K, ModifierKeys.Control));
        });
    }

    [Fact]
    public void Duplicate_IsFlaggedOnBothRows_AndClearResolvesIt()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var fake = new FakeBridge();
            var panel = new HotkeySettingsPanel(fake.Config, fake.Bridge);

            panel.BeginRecording(HotkeyAction.NextLayout);
            panel.HandleKey(Key.L, ModifierKeys.Control | ModifierKeys.Alt);

            Assert.Equal(HotkeyProblem.Duplicate, panel.ProblemOf(HotkeyAction.NextLayout));
            Assert.Equal(HotkeyProblem.Duplicate, panel.ProblemOf(HotkeyAction.ToggleOverlay));

            panel.Clear(HotkeyAction.NextLayout);

            Assert.Equal("", fake.Config.NextLayout);
            Assert.Equal("未设置", panel.KeyBox(HotkeyAction.NextLayout).Content);
            Assert.Equal(HotkeyProblem.None, panel.ProblemOf(HotkeyAction.ToggleOverlay));
        });
    }

    [Fact]
    public void InUse_FromTheAppIsShown()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var fake = new FakeBridge();
            fake.InUse[HotkeyAction.ToggleOverlay] = HotkeyProblem.InUse;

            var panel = new HotkeySettingsPanel(fake.Config, fake.Bridge);

            Assert.Equal(HotkeyProblem.InUse, panel.ProblemOf(HotkeyAction.ToggleOverlay));
        });
    }

    [Fact]
    public void GlobalPage_HasHotkeySection_OnlyWhenBridgeGiven()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var session = new EditorControllerTests.Session();
            new WindowInteropHelper(session.Window).EnsureHandle();
            var config = DefaultConfig.Create();
            var fake = new FakeBridge();
            var theme = ThemeCatalog.Resolve(config, config.ActiveLayout!);
            var with = new InspectorWindow(session.Window, session.Editor, () => theme, config, _ => { }, null, fake.Bridge);
            var without = new InspectorWindow(session.Window, session.Editor, () => theme, config, _ => { });
            try
            {
                with.Refresh();
                without.Refresh();

                Assert.NotNull(with.HotkeyPanel);
                Assert.Null(without.HotkeyPanel);
            }
            finally
            {
                with.Close();
                without.Close();
            }
        });
    }
}
