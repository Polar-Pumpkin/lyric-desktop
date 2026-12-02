using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LyricOverlay.App.Editor;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Overlay.Renderers;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Theming;
using T = LyricOverlay.Core.Config.Theme.TokenNames;

namespace LyricOverlay.App.Tests;

/// <summary>
/// The inspector card: schema-driven rows commit through the editor document, and the window rebuilds
/// its page from the selection, filters it by the search box, and offers style presets.
/// </summary>
public sealed class InspectorTests
{
    private static readonly ResolvedTheme Theme = ThemeCatalog.Resolve(DefaultConfig.Create(), DefaultConfig.Create().ActiveLayout!);

    [Fact]
    public void Number_row_commits_on_enter_and_reverts_invalid_text()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var element = ElementCatalog.Create(ElementType.Cover, Array.Empty<string>());
            var spec = Spec(element, "Frame.Width");
            var commits = new List<(object? Value, bool Coalesce)>();
            var row = new InspectorBuilder(() => Theme, (s, v, c) => commits.Add((v, c))).Build(Field(spec, 320.0));

            var box = (TextBox)((Panel)row.Editor).Children[0];
            Assert.Equal("320", box.Text);

            box.Text = "480";
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new StubPresentationSource(), 0, Key.Enter)
            {
                RoutedEvent = UIElement.KeyDownEvent,
            });
            Assert.Equal([(480.0, false)], commits);

            // The window syncs rows after each content change; invalid text reverts to that value.
            row.Update(Field(spec, 480.0));
            box.Text = "abc";
            box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
            Assert.Single(commits);
            Assert.Equal("480", box.Text);
        });
    }

    [Fact]
    public void Slider_drag_is_one_undo_step_and_sync_does_not_push_history()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var session = new EditorControllerTests.Session();
            var document = session.Editor.Document;
            var element = document.Layout!.Elements[0];
            document.SelectOnly(element.Id);

            var spec = Spec(element, "Opacity");
            var builder = new InspectorBuilder(() => Theme, (s, v, c) => document.SetParam(s.Path, v, c));
            var row = builder.Build(Field(spec, element.Opacity));

            var slider = (Slider)((Grid)row.Editor).Children[0];
            slider.Value = 0.4;
            slider.Value = 0.2;
            Assert.Equal(0.2, element.Opacity, 3);
            Assert.True(document.CanUndo);

            // Undo restores a snapshot, so read the element back from the layout.
            document.Undo();
            Assert.Equal(1, document.Find(element.Id)!.Opacity, 3);
            Assert.False(document.CanUndo);

            // A programmatic refresh must not look like an edit.
            row.Update(Field(spec, 0.6));
            Assert.Equal(1, document.Find(element.Id)!.Opacity, 3);
            Assert.False(document.CanUndo);
            Assert.Equal("60%", ((TextBlock)((Grid)row.Editor).Children[1]).Text);
        });
    }

    [Fact]
    public void Toggle_and_choice_rows_commit_their_selection()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var progress = ElementCatalog.Create(ElementType.Progress, Array.Empty<string>());
            var commits = new List<object?>();
            var builder = new InspectorBuilder(() => Theme, (_, v, _) => commits.Add(v));

            var toggle = builder.Build(Field(Spec(progress, "Visible"), true));
            var check = (CheckBox)toggle.Editor;
            Assert.True(check.IsChecked);
            check.IsChecked = false;
            check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal([false], commits);

            var style = builder.Build(Field(Spec(progress, "Props.Style"), RatioStyle.Bar));
            var combo = (ComboBox)style.Editor;
            Assert.Equal("条形", combo.SelectedItem);
            combo.SelectedIndex = combo.Items.IndexOf("圆环");
            Assert.Equal(RatioStyle.Ring, commits[^1]);

            var spectrum = ElementCatalog.Create(ElementType.Spectrum, Array.Empty<string>());
            var fps = builder.Build(Field(Spec(spectrum, "Props.Fps"), 30));
            var fpsCombo = (ComboBox)fps.Editor;
            fpsCombo.SelectedIndex = fpsCombo.Items.IndexOf("60");
            Assert.Equal(60.0, commits[^1]);
        });
    }

    [Fact]
    public void Color_row_offers_theme_tokens_and_syncs_without_committing()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var element = ElementCatalog.Create(ElementType.Progress, Array.Empty<string>());
            var spec = Spec(element, "Props.BarColor");
            var commits = new List<object?>();
            var row = new InspectorBuilder(() => Theme, (_, v, _) => commits.Add(v)).Build(Field(spec, "@accent"));

            var link = (ComboBox)((Panel)row.Editor).Children[1];
            Assert.Equal("强调色", link.SelectedItem);

            link.SelectedIndex = link.Items.IndexOf("文字");
            Assert.Equal(ResolvedTheme.Token(T.Text), commits.Single());

            commits.Clear();
            row.Update(Field(spec, ResolvedTheme.Token(T.Shadow)));
            Assert.Empty(commits);
            Assert.Equal("阴影", link.SelectedItem);
            Assert.Equal(Theme.Resolve(ResolvedTheme.Token(T.Shadow), "#FFFFFFFF"), ((ColorField)((Panel)row.Editor).Children[0]).Text);
        });
    }

    [Fact]
    public void Mixed_field_shows_an_empty_editor_and_a_hint()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var element = ElementCatalog.Create(ElementType.Cover, Array.Empty<string>());
            var spec = Spec(element, "Frame.Width");
            var row = new InspectorBuilder(() => Theme, (_, _, _) => { }).Build(Field(spec, null, mixed: true));

            Assert.Equal("", ((TextBox)((Panel)row.Editor).Children[0]).Text);
            Assert.Contains("值不同", ((TextBlock)((Grid)row.Visual).Children[0]).ToolTip as string);
        });
    }

    [Fact]
    public void Window_header_names_the_selection()
    {
        WithWindow((window, session) =>
        {
            var document = session.Editor.Document;
            window.Refresh();
            Assert.Equal("属性", window.HeaderText);

            var element = document.Layout!.Elements[0];
            document.SelectOnly(element.Id);
            Assert.Equal(element.Label, window.HeaderText);

            document.SelectAll();
            Assert.Equal($"已选择 {document.Selection.Count} 个元素", window.HeaderText);
        });
    }

    [Fact]
    public void Window_rows_follow_the_schema_page_of_the_selection()
    {
        WithWindow((window, session) =>
        {
            var document = session.Editor.Document;
            var progress = document.Layout!.Elements.Single(e => e.Type == ElementType.Progress);
            document.SelectOnly(progress.Id);

            var page = InspectorModel.Build(new[] { progress });
            Assert.Equal(page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields)).Select(f => f.Spec.Path), window.Rows.Select(r => r.Spec.Path));

            document.SelectAll();
            var shared = InspectorModel.Build(document.SelectedElements.ToList());
            Assert.Equal(shared.Basic.Concat(shared.Advanced.SelectMany(g => g.Fields)).Select(f => f.Spec.Path), window.Rows.Select(r => r.Spec.Path));
        });
    }

    [Fact]
    public void Preset_chip_applies_the_preset_and_marks_itself_active()
    {
        WithWindow((window, session) =>
        {
            var document = session.Editor.Document;
            var karaoke = document.Layout!.Elements.Single(e => e.Type == ElementType.Karaoke);
            document.SelectOnly(karaoke.Id);

            var preset = window.PresetChips.Single(c => c.Preset.Name == "朴素");
            Assert.Equal(Brushes.Transparent, preset.Chip.BorderBrush);

            ((Button)preset.Chip.Child).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            foreach (var (path, value) in preset.Preset.Values)
            {
                Assert.Equal(value, InspectorModel.SpecFor(karaoke, path)!.GetValue(karaoke));
            }

            Assert.NotEqual(Brushes.Transparent, preset.Chip.BorderBrush);
        });
    }

    [Fact]
    public void Search_filters_rows_and_hides_presets()
    {
        WithWindow((window, session) =>
        {
            var document = session.Editor.Document;
            document.SelectOnly(document.Layout!.Elements.Single(e => e.Type == ElementType.Progress).Id);
            Assert.NotEmpty(window.PresetChips);

            window.SearchBox.Text = "字号";
            Assert.All(window.Rows, r => Assert.Contains("字号", r.Spec.Label + r.Spec.Group));
            Assert.Contains(window.Rows, r => r.Spec.Path == "Props.FontSize");
            Assert.Empty(window.PresetChips);

            window.SearchBox.Text = "不存在的参数";
            Assert.Empty(window.Rows);
        });
    }

    [Fact]
    public void Content_change_updates_rows_without_rebuilding_them()
    {
        WithWindow((window, session) =>
        {
            var document = session.Editor.Document;
            var element = document.Layout!.Elements[0];
            document.SelectOnly(element.Id);

            var row = window.Rows.Single(r => r.Spec.Path == "Opacity");
            document.SetParam("Opacity", 0.5);
            Assert.Same(row, window.Rows.Single(r => r.Spec.Path == "Opacity"));
            Assert.Equal(0.5, ((Slider)((Grid)row.Editor).Children[0]).Value, 3);
        });
    }

    // ---- canvas / global page ----

    [Fact]
    public void Nothing_selected_shows_the_global_page_when_a_config_is_supplied()
    {
        WithGlobalWindow((window, session, config, changed) =>
        {
            window.Refresh();

            Assert.Equal("画布 / 全局", window.HeaderText);
            var page = InspectorModel.BuildGlobal(config);
            Assert.Equal(
                page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields)).Select(f => f.Spec.Path),
                window.Rows.Select(r => r.Spec.Path));
            Assert.Equal(GlobalSchema.All.Count, window.Rows.Count);
            Assert.Empty(window.PresetChips);
            Assert.Empty(changed);
        });
    }

    [Fact]
    public void Global_toggle_writes_the_config_and_reports_the_change_without_touching_undo()
    {
        WithGlobalWindow((window, session, config, changed) =>
        {
            window.Refresh();
            var row = window.Rows.Single(r => r.Spec.Path == "General.AutoStart");
            var check = (CheckBox)row.Editor;
            Assert.False(check.IsChecked);

            check.IsChecked = true;
            check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.True(config.General.AutoStart);
            Assert.Equal(["General.AutoStart"], changed);
            Assert.False(session.Editor.Document.CanUndo);
        });
    }

    [Fact]
    public void Global_number_is_normalised_and_the_row_shows_the_stored_value()
    {
        WithGlobalWindow((window, session, config, changed) =>
        {
            window.Refresh();
            var row = window.Rows.Single(r => r.Spec.Path == "Lyrics.OffsetMs");
            var box = (TextBox)((Panel)row.Editor).Children[0];

            box.Text = "999999";
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new StubPresentationSource(), 0, Key.Enter)
            {
                RoutedEvent = UIElement.KeyDownEvent,
            });

            Assert.Equal(60000, config.Lyrics.OffsetMs);
            Assert.Equal(["Lyrics.OffsetMs"], changed);
            Assert.Same(row, window.Rows.Single(r => r.Spec.Path == "Lyrics.OffsetMs"));
            Assert.Equal("60000", box.Text);
        });
    }

    [Fact]
    public void Global_choice_offers_connection_modes_with_labels()
    {
        WithGlobalWindow((window, session, config, changed) =>
        {
            window.Refresh();
            var combo = (ComboBox)window.Rows.Single(r => r.Spec.Path == "Connection.Mode").Editor;
            Assert.Equal(["自动", "旧版 API", "MCP"], combo.Items.Cast<string>());
            Assert.Equal("自动", combo.SelectedItem);

            combo.SelectedIndex = combo.Items.IndexOf("MCP");

            Assert.Equal(ConnectionMode.Mcp, config.Connection.Mode);
            Assert.Equal(["Connection.Mode"], changed);
        });
    }

    [Fact]
    public void Global_search_filters_the_global_rows()
    {
        WithGlobalWindow((window, session, config, changed) =>
        {
            window.Refresh();
            window.SearchBox.Text = "描边";

            Assert.Equal(
                ["General.ShowOutline", "General.OutlineColor", "General.OutlineThickness"],
                window.Rows.Select(r => r.Spec.Path));

            window.SearchBox.Text = "不存在的参数";
            Assert.Empty(window.Rows);
        });
    }

    [Fact]
    public void Selecting_an_element_swaps_to_the_element_page_and_deselecting_returns_to_global()
    {
        WithGlobalWindow((window, session, config, changed) =>
        {
            var document = session.Editor.Document;
            window.Refresh();
            Assert.All(window.Rows, r => Assert.Equal(typeof(AppConfig), r.Spec.RootType));

            var element = document.Layout!.Elements[0];
            document.SelectOnly(element.Id);
            Assert.Equal(element.Label, window.HeaderText);
            Assert.All(window.Rows, r => Assert.Equal(typeof(Element), r.Spec.RootType));

            document.ClearSelection();
            Assert.Equal("画布 / 全局", window.HeaderText);
            Assert.Equal(GlobalSchema.All.Count, window.Rows.Count);
            Assert.All(window.Rows, r => Assert.Equal(typeof(AppConfig), r.Spec.RootType));
        });
    }

    [Fact]
    public void Without_a_config_nothing_selected_shows_only_the_hint()
    {
        WithWindow((window, session) =>
        {
            window.Refresh();

            Assert.Equal("属性", window.HeaderText);
            Assert.Empty(window.Rows);
        });
    }

    [Fact]
    public void Card_follows_the_selection_while_it_is_dragged_and_stays_beside_it()
    {
        WithWindow((window, session) =>
        {
            var host = session.Window.Hosts[0];
            var start = new Point(host.Bounds.Left + (host.Bounds.Width / 2), host.Bounds.Top + (host.Bounds.Height / 2));
            session.Editor.PointerDown(start, ModifierKeys.Alt);
            var positions = new List<(double Left, double Top)>();
            foreach (var step in new[] { 40.0, 200.0, 400.0 })
            {
                session.Editor.PointerMove(new Point(start.X - step, start.Y + step), ModifierKeys.Alt);
                positions.Add((window.Left, window.Top));

                var bounds = session.Editor.SelectionScreenBounds()!.Value;
                var card = new Rect(window.Left, window.Top, 340, 10);
                Assert.False(card.IntersectsWith(new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height)));
            }

            session.Editor.PointerUp(new Point(start.X - 400, start.Y + 400));
            Assert.Equal(3, positions.Distinct().Count());
        });
    }

    private static void WithGlobalWindow(Action<InspectorWindow, EditorControllerTests.Session, AppConfig, List<string>> body)
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var session = new EditorControllerTests.Session();
            new WindowInteropHelper(session.Window).EnsureHandle();
            var config = DefaultConfig.Create();
            var changed = new List<string>();
            var window = new InspectorWindow(session.Window, session.Editor, () => Theme, config, spec => changed.Add(spec.Path));
            try
            {
                body(window, session, config, changed);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void WithWindow(Action<InspectorWindow, EditorControllerTests.Session> body)
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var session = new EditorControllerTests.Session();
            new WindowInteropHelper(session.Window).EnsureHandle();
            var window = new InspectorWindow(session.Window, session.Editor, () => Theme);
            try
            {
                body(window, session);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static ParamSpec Spec(Element element, string path)
        => ParamSchema.For(element.Type).Single(s => s.Path == path);

    private static InspectorField Field(ParamSpec spec, object? value, bool mixed = false)
        => new(spec, value, mixed);

    /// <summary>Keyboard events need a presentation source; a windowless stub is enough for KeyDown routing.</summary>
    private sealed class StubPresentationSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;

        public override bool IsDisposed => false;

        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
}
