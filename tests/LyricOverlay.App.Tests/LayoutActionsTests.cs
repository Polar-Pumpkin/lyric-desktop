using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using LyricOverlay.App.Editor;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.App.Tests;

public sealed class LayoutActionsTests
{
    [Fact]
    public void New_prompts_for_a_name_switches_to_it_and_saves()
    {
        var h = new Harness();
        h.Dialogs.Answers.Enqueue("夜间");

        h.Actions.New();

        Assert.Equal(2, h.Config.Layouts.Count);
        Assert.Equal("夜间", h.Config.ActiveLayout!.Name);
        Assert.Equal(1, h.Saves);
        Assert.Equal(1, h.Changes);
        Assert.Equal(1, h.ContentChanges);
    }

    [Fact]
    public void Cancelled_prompt_changes_nothing()
    {
        var h = new Harness();
        h.Dialogs.Answers.Enqueue(null);

        h.Actions.New();

        Assert.Single(h.Config.Layouts);
        Assert.Equal(0, h.Saves);
    }

    [Fact]
    public void Switching_resets_history_and_selection_and_persists()
    {
        var h = new Harness();
        var first = h.Config.ActiveLayout!;
        var second = LayoutSchemes.Create(h.Config, "第二");
        h.Document.SelectOnly(first.Elements[0].Id);

        h.Actions.Switch(second.Id);

        Assert.Equal(second.Id, h.Config.ActiveLayoutId);
        Assert.Empty(h.Document.Selection);
        Assert.False(h.Document.CanUndo);
        Assert.Equal(1, h.Saves);
        Assert.Equal(1, h.ContentChanges);

        h.Actions.Switch(second.Id);
        Assert.Equal(1, h.Saves);
    }

    [Fact]
    public void Duplicate_activates_the_copy()
    {
        var h = new Harness();
        var original = h.Config.ActiveLayout!;

        h.Actions.Duplicate();

        Assert.Equal(2, h.Config.Layouts.Count);
        Assert.NotEqual(original.Id, h.Config.ActiveLayoutId);
        Assert.Equal(original.Elements.Count, h.Config.ActiveLayout!.Elements.Count);
    }

    [Fact]
    public void Rename_renames_the_active_layout()
    {
        var h = new Harness();
        h.Dialogs.Answers.Enqueue("桌面");

        h.Actions.Rename();

        Assert.Equal("桌面", h.Config.ActiveLayout!.Name);
        Assert.Equal(1, h.Saves);
    }

    [Fact]
    public void Delete_needs_confirmation_and_a_second_layout()
    {
        var h = new Harness();
        h.Dialogs.Confirms.Enqueue(true);
        Assert.False(h.Actions.CanDelete);
        h.Actions.Delete();
        Assert.Single(h.Config.Layouts);

        var second = LayoutSchemes.Create(h.Config, "第二");
        LayoutSchemes.Activate(h.Config, second.Id);
        h.Dialogs.Confirms.Clear();
        h.Dialogs.Confirms.Enqueue(false);
        h.Actions.Delete();
        Assert.Equal(2, h.Config.Layouts.Count);

        h.Dialogs.Confirms.Enqueue(true);
        h.Actions.Delete();
        Assert.Single(h.Config.Layouts);
        Assert.Equal(DefaultConfig.DefaultLayoutId, h.Config.ActiveLayoutId);
    }

    [Fact]
    public void Export_then_import_round_trips_the_layout()
    {
        var h = new Harness();
        var dir = Directory.CreateTempSubdirectory("lyriclayout-");
        try
        {
            var path = Path.Combine(dir.FullName, "a" + LayoutExchange.FileExtension);
            h.Dialogs.ExportPath = path;
            h.Actions.Export();
            Assert.True(File.Exists(path));
            Assert.Equal("默认" + LayoutExchange.FileExtension, h.Dialogs.SuggestedName);

            h.Dialogs.ImportPath = path;
            h.Actions.Import();

            Assert.Equal(2, h.Config.Layouts.Count);
            var original = h.Config.Layouts[0];
            var imported = h.Config.ActiveLayout!;
            Assert.NotEqual(original.Id, imported.Id);
            Assert.Equal(
                original.Elements.Select(e => (e.Type, e.Frame.OffsetX, e.Frame.OffsetY)),
                imported.Elements.Select(e => (e.Type, e.Frame.OffsetX, e.Frame.OffsetY)));
            Assert.Empty(h.Dialogs.Errors);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void Importing_a_bad_file_reports_an_error_and_keeps_the_config()
    {
        var h = new Harness();
        var dir = Directory.CreateTempSubdirectory("lyriclayout-");
        try
        {
            var path = Path.Combine(dir.FullName, "bad.json");
            File.WriteAllText(path, "{ not json");
            h.Dialogs.ImportPath = path;

            h.Actions.Import();

            Assert.Single(h.Config.Layouts);
            Assert.Single(h.Dialogs.Errors);
            Assert.Equal(0, h.Saves);

            h.Dialogs.ImportPath = Path.Combine(dir.FullName, "missing.json");
            h.Actions.Import();
            Assert.Equal(2, h.Dialogs.Errors.Count);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Theory]
    [InlineData("默认", "默认.lyriclayout.json")]
    [InlineData("a/b:c", "a_b_c.lyriclayout.json")]
    [InlineData("  ", "layout.lyriclayout.json")]
    public void Suggested_file_name_is_safe(string name, string expected)
        => Assert.Equal(expected, LayoutActions.SuggestedFileName(name));

    [Fact]
    public void Built_in_themes_are_read_only_until_saved_as()
    {
        var h = new Harness();
        var builtIn = ThemeCatalog.Find(h.Config.ActiveLayout!.ThemeId, h.Config.Themes);
        Assert.True(ThemeCatalog.IsBuiltIn(builtIn.Id));

        h.Actions.SetThemeToken(builtIn.Id, Theme.TokenNames.Accent, "#FFFF0000");
        Assert.Equal(0, h.Saves);

        h.Dialogs.Answers.Enqueue("我的");
        var copy = h.Actions.SaveThemeAs(builtIn);

        Assert.NotNull(copy);
        Assert.Equal(copy!.Id, h.Config.ActiveLayout!.ThemeId);
        h.Actions.SetThemeToken(copy.Id, Theme.TokenNames.Accent, "#FFFF0000");
        Assert.Equal("#FFFF0000", ThemeEditing.FindUser(h.Config, copy.Id)!.Tokens[Theme.TokenNames.Accent]);
        Assert.Equal(2, h.Saves);
    }

    [Fact]
    public void Deleting_a_user_theme_falls_back_to_the_default()
    {
        var h = new Harness();
        var copy = ThemeEditing.SaveAs(h.Config, ThemeCatalog.Default, "我的");
        h.Actions.AssignTheme(copy.Id);
        Assert.Equal(copy.Id, h.Config.ActiveLayout!.ThemeId);

        h.Dialogs.Confirms.Enqueue(true);
        h.Actions.DeleteTheme(copy.Id);

        Assert.Empty(h.Config.Themes);
        Assert.Equal(Theme.DefaultId, h.Config.ActiveLayout!.ThemeId);
    }

    [Fact]
    public void Toolbar_layout_button_shows_the_active_layout_and_follows_switches()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var dialogs = new FakeDialogs();
            var actions = new LayoutActions(s.Config, s.Editor.Document, () => { }, dialogs);
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => { }, actions);
            try
            {
                Assert.True(toolbar.LayoutButton.IsEnabled);
                Assert.True(toolbar.ThemeButton.IsEnabled);
                Assert.Contains("默认", Texts(toolbar.LayoutButton));

                dialogs.Answers.Enqueue("夜间");
                actions.New();

                Assert.Contains("夜间", Texts(toolbar.LayoutButton));
            }
            finally
            {
                toolbar.Close();
            }
        });
    }

    [Fact]
    public void Toolbar_without_layout_actions_disables_the_dropdowns()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => { });
            try
            {
                Assert.False(toolbar.LayoutButton.IsEnabled);
                Assert.False(toolbar.ThemeButton.IsEnabled);
            }
            finally
            {
                toolbar.Close();
            }
        });
    }

    [Fact]
    public void Theme_editor_is_read_only_for_built_ins_and_edits_user_themes()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var dialogs = new FakeDialogs();
            var actions = new LayoutActions(s.Config, s.Editor.Document, () => { }, dialogs);
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => { }, actions);
            try
            {
                toolbar.ToggleThemeEditor();
                var editor = toolbar.ThemeEditor!;
                Assert.NotNull(editor);
                Assert.True(editor.ReadOnly);
                Assert.All(editor.ColorFields.Values, f => Assert.False(f.IsEnabled));
                Assert.False(editor.DeleteButton!.IsEnabled);

                dialogs.Answers.Enqueue("我的");
                editor.SaveAsButton!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                Assert.False(editor.ReadOnly);
                Assert.All(editor.ColorFields.Values, f => Assert.True(f.IsEnabled));
                Assert.True(editor.DeleteButton!.IsEnabled);
                Assert.Equal(ThemeCatalog.All(s.Config.Themes).Count, editor.ThemePicker.Items.Count);

                var id = editor.Current.Id;
                actions.SetThemeToken(id, Theme.TokenNames.Accent, "#FF112233");
                Assert.Equal("#FF112233", editor.ColorFields[Theme.TokenNames.Accent].Text, ignoreCase: true);

                toolbar.ToggleThemeEditor();
                Assert.Null(toolbar.ThemeEditor);
                Assert.False(editor.IsVisible);
            }
            finally
            {
                toolbar.Close();
            }
        });
    }

    private static string Texts(DependencyObject root)
    {
        var parts = new List<string>();
        Walk(root);
        return string.Join(" ", parts);

        void Walk(object node)
        {
            switch (node)
            {
                case TextBlock t:
                    parts.Add(t.Text);
                    break;
                case ContentControl c when c.Content is not null:
                    Walk(c.Content);
                    break;
                case Panel p:
                    foreach (var child in p.Children)
                    {
                        Walk(child);
                    }

                    break;
                case string text:
                    parts.Add(text);
                    break;
            }
        }
    }

    private sealed class Harness
    {
        public Harness()
        {
            Config = DefaultConfig.Create();
            Document = new EditorDocument(() => Config.ActiveLayout, SystemClock.Instance);
            Document.ContentChanged += () => ContentChanges++;
            Actions = new LayoutActions(Config, Document, () => Saves++, Dialogs);
            Actions.Changed += () => Changes++;
        }

        public AppConfig Config { get; }

        public EditorDocument Document { get; }

        public FakeDialogs Dialogs { get; } = new();

        public LayoutActions Actions { get; }

        public int Saves { get; private set; }

        public int Changes { get; private set; }

        public int ContentChanges { get; private set; }
    }

    private sealed class FakeDialogs : ILayoutDialogs
    {
        public Queue<string?> Answers { get; } = new();

        public Queue<bool> Confirms { get; } = new();

        public List<string> Errors { get; } = [];

        public string? ImportPath { get; set; }

        public string? ExportPath { get; set; }

        public string? SuggestedName { get; private set; }

        public string? Prompt(string title, string label, string initial)
            => Answers.Count > 0 ? Answers.Dequeue() : null;

        public bool Confirm(string message) => Confirms.Count > 0 && Confirms.Dequeue();

        public string? ChooseImportFile() => ImportPath;

        public string? ChooseExportFile(string suggestedFileName)
        {
            SuggestedName = suggestedFileName;
            return ExportPath;
        }

        public void ShowError(string message) => Errors.Add(message);
    }
}
