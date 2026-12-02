using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LyricOverlay.App.Editor;

namespace LyricOverlay.App.Tests;

public sealed class LayerPanelTests
{
    [Fact]
    public void Rows_list_the_front_most_element_first()
    {
        WithPanel((panel, s) =>
        {
            var elements = s.Config.ActiveLayout!.Elements;

            Assert.Equal(elements.Count, panel.Rows.Count);
            Assert.Equal(elements.Select(e => e.Id).Reverse(), panel.Rows.Select(r => r.Id));
        });
    }

    [Fact]
    public void Eye_button_toggles_visibility_and_is_undoable()
    {
        WithPanel((panel, s) =>
        {
            var id = panel.Rows[0].Id;
            Assert.True(s.Editor.Document.Find(id)!.Visible);

            Click(panel.Rows[0].EyeButton);

            Assert.False(s.Editor.Document.Find(id)!.Visible);
            Assert.Equal(id, panel.Rows[0].Id);

            Click(panel.Rows[0].EyeButton);
            Assert.True(s.Editor.Document.Find(id)!.Visible);

            s.Editor.Document.Undo();
            Assert.False(s.Editor.Document.Find(id)!.Visible);
        });
    }

    [Fact]
    public void Dropping_a_row_reorders_the_layout_and_is_undoable()
    {
        WithPanel((panel, s) =>
        {
            var before = s.Config.ActiveLayout!.Elements.Select(e => e.Id).ToList();
            var backMost = panel.Rows[^1].Id;

            // Gap 0 is above the front-most row.
            Assert.True(panel.DropAt(backMost, 0));

            var after = s.Config.ActiveLayout!.Elements.Select(e => e.Id).ToList();
            Assert.Equal(backMost, after[^1]);
            Assert.Equal(after.Reverse<string>(), panel.Rows.Select(r => r.Id));

            s.Editor.Document.Undo();
            Assert.Equal(before, s.Config.ActiveLayout!.Elements.Select(e => e.Id));
            Assert.Equal(before.AsEnumerable().Reverse(), panel.Rows.Select(r => r.Id));
        });
    }

    [Fact]
    public void Dropping_a_row_next_to_itself_changes_nothing()
    {
        WithPanel((panel, s) =>
        {
            var before = s.Config.ActiveLayout!.Elements.Select(e => e.Id).ToList();
            var id = panel.Rows[1].Id;

            Assert.False(panel.DropAt(id, 1));
            Assert.False(panel.DropAt(id, 2));

            Assert.Equal(before, s.Config.ActiveLayout!.Elements.Select(e => e.Id));
            Assert.False(s.Editor.Document.CanUndo);
        });
    }

    [Fact]
    public void Row_press_selects_the_element_and_ctrl_adds_to_the_selection()
    {
        WithPanel((panel, s) =>
        {
            var first = panel.Rows[0].Id;
            var second = panel.Rows[1].Id;

            Press(panel.Rows[0].Border);
            Assert.True(s.Editor.Document.IsSelected(first));
            Assert.False(s.Editor.Document.IsSelected(second));

            Press(panel.Rows[1].Border);
            Assert.False(s.Editor.Document.IsSelected(first));
            Assert.True(s.Editor.Document.IsSelected(second));
        });
    }

    [Fact]
    public void Selecting_on_the_canvas_highlights_the_row()
    {
        WithPanel((panel, s) =>
        {
            var plain = panel.Rows[1].Border.Background;
            s.Editor.Document.SelectOnly(panel.Rows[0].Id);

            Assert.NotEqual(plain, panel.Rows[0].Border.Background);
            Assert.Equal(plain, panel.Rows[1].Border.Background);
        });
    }

    [Fact]
    public void Rename_commits_on_enter_and_is_undoable()
    {
        WithPanel((panel, s) =>
        {
            var id = panel.Rows[0].Id;

            panel.BeginRename(id);
            Assert.NotNull(panel.RenameBox);
            panel.RenameBox!.Text = "主歌词";
            panel.RenameBox.RaiseEvent(KeyDown(Key.Enter));

            Assert.Equal("主歌词", s.Editor.Document.Find(id)!.Name);
            Assert.Null(panel.RenameBox);
            Assert.Equal("主歌词", Label(panel.Rows[0]));

            s.Editor.Document.Undo();
            Assert.NotEqual("主歌词", s.Editor.Document.Find(id)!.Name);
        });
    }

    [Fact]
    public void Rename_escape_cancels_and_keeps_the_name()
    {
        WithPanel((panel, s) =>
        {
            var id = panel.Rows[0].Id;
            var before = s.Editor.Document.Find(id)!.Label;

            panel.BeginRename(id);
            panel.RenameBox!.Text = "不会保存";
            panel.RenameBox.RaiseEvent(KeyDown(Key.Escape));

            Assert.Equal(before, s.Editor.Document.Find(id)!.Label);
            Assert.Null(panel.RenameBox);
            Assert.False(s.Editor.Document.CanUndo);
        });
    }

    [Fact]
    public void Rename_to_the_unchanged_default_label_records_no_edit()
    {
        WithPanel((panel, s) =>
        {
            var id = panel.Rows[0].Id;

            panel.BeginRename(id);
            panel.RenameBox!.RaiseEvent(KeyDown(Key.Enter));

            Assert.False(s.Editor.Document.CanUndo);
        });
    }

    [Fact]
    public void Rename_to_blank_restores_the_default_label()
    {
        WithPanel((panel, s) =>
        {
            var id = panel.Rows[0].Id;
            s.Editor.Document.Rename(id, "自定义");

            panel.BeginRename(id);
            panel.RenameBox!.Text = "   ";
            panel.RenameBox.RaiseEvent(KeyDown(Key.Enter));

            Assert.True(string.IsNullOrEmpty(s.Editor.Document.Find(id)!.Name));
            Assert.Equal(s.Editor.Document.Find(id)!.Label, Label(panel.Rows[0]));
        });
    }

    [Fact]
    public void Deleting_an_element_removes_its_row()
    {
        WithPanel((panel, s) =>
        {
            var count = panel.Rows.Count;
            s.Editor.Document.SelectOnly(panel.Rows[0].Id);

            s.Editor.Document.DeleteSelected();

            Assert.Equal(count - 1, panel.Rows.Count);
        });
    }

    [Fact]
    public void Gap_is_the_number_of_rows_above_the_pointer()
    {
        var mids = new List<double> { 19, 57, 95 };

        Assert.Equal(0, LayerPanelWindow.GapAt(mids, 5));
        Assert.Equal(1, LayerPanelWindow.GapAt(mids, 30));
        Assert.Equal(2, LayerPanelWindow.GapAt(mids, 80));
        Assert.Equal(3, LayerPanelWindow.GapAt(mids, 400));
    }

    [Fact]
    public void Close_button_closes_the_panel()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var panel = new LayerPanelWindow(s.Window, s.Editor);
            var closed = false;
            panel.Closed += (_, _) => closed = true;

            Click(panel.CloseButton);

            Assert.True(closed);
        });
    }

    [Fact]
    public void Toolbar_layers_button_opens_and_closes_the_panel()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => { });
            try
            {
                Assert.Null(toolbar.LayerPanel);

                Click(toolbar.LayersButton);
                var panel = toolbar.LayerPanel;
                Assert.NotNull(panel);
                Assert.True(panel!.IsVisible);

                Click(toolbar.LayersButton);
                Assert.Null(toolbar.LayerPanel);
                Assert.False(panel.IsVisible);
            }
            finally
            {
                toolbar.Close();
            }
        });
    }

    [Fact]
    public void Closing_the_toolbar_closes_the_open_panel()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => { });
            Click(toolbar.LayersButton);
            var panel = toolbar.LayerPanel!;

            toolbar.Close();

            Assert.False(panel.IsVisible);
            Assert.Null(toolbar.LayerPanel);
        });
    }

    private static void WithPanel(Action<LayerPanelWindow, EditorControllerTests.Session> body)
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var session = new EditorControllerTests.Session();
            new WindowInteropHelper(session.Window).EnsureHandle();
            var panel = new LayerPanelWindow(session.Window, session.Editor);
            try
            {
                body(panel, session);
            }
            finally
            {
                panel.Close();
            }
        });
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Label(LayerPanelWindow.LayerRow row) =>
        ((TextBlock)row.NameHost.Child).Text;

    private static void Press(UIElement target) =>
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
        });

    private static KeyEventArgs KeyDown(Key key) =>
        new(Keyboard.PrimaryDevice, new StubSource(), 0, key) { RoutedEvent = UIElement.KeyDownEvent };

    /// <summary>Keyboard events need a presentation source; a windowless stub is enough for KeyDown routing.</summary>
    private sealed class StubSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;

        public override bool IsDisposed => false;

        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
}
