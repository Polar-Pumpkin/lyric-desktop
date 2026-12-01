using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using LyricOverlay.App.Editor;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Overlay.Renderers;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.App.Tests;

public sealed class EditorControllerTests
{
    private const double Width = 1920;
    private const double Height = 1040;

    [Fact]
    public void Click_selects_the_element_under_the_pointer()
    {
        Sta(s =>
        {
            var target = s.Window.Hosts[0];
            s.Click(Center(target));

            Assert.Equal(new[] { target.Element.Id }, s.Editor.Document.Selection);
        });
    }

    [Fact]
    public void Click_on_empty_canvas_clears_the_selection()
    {
        Sta(s =>
        {
            s.Click(Center(s.Window.Hosts[0]));
            Assert.NotEmpty(s.Editor.Document.Selection);

            s.Click(s.EmptyPoint());

            Assert.Empty(s.Editor.Document.Selection);
        });
    }

    [Fact]
    public void Dragging_moves_the_element_and_undo_puts_it_back()
    {
        Sta(s =>
        {
            var host = s.Window.Hosts[0];
            var before = host.Bounds;

            s.Drag(Center(host), 80, 40, ModifierKeys.Alt);

            Assert.Equal(before.Left + 80, host.Bounds.Left, 1);
            Assert.Equal(before.Top + 40, host.Bounds.Top, 1);
            Assert.True(s.Editor.Document.CanUndo);

            Assert.True(s.Editor.HandleKey(Key.Z, ModifierKeys.Control));
            Assert.Equal(before.Left, host.Bounds.Left, 1);
            Assert.Equal(before.Top, host.Bounds.Top, 1);

            Assert.True(s.Editor.HandleKey(Key.Y, ModifierKeys.Control));
            Assert.Equal(before.Left + 80, host.Bounds.Left, 1);
        });
    }

    [Fact]
    public void A_click_without_movement_does_not_create_an_undo_step()
    {
        Sta(s =>
        {
            s.Click(Center(s.Window.Hosts[0]));

            Assert.False(s.Editor.Document.CanUndo);
        });
    }

    [Fact]
    public void Dragging_a_corner_grip_resizes_the_selected_cover()
    {
        Sta(s =>
        {
            var cover = s.Window.Hosts.First(h => h.Element.Type == ElementType.Cover);
            s.Click(Center(cover));
            var before = cover.Bounds;

            // Grab the bottom-right grip and pull it outwards.
            s.Drag(new Point(before.Right, before.Bottom), 60, 60, ModifierKeys.None);

            Assert.True(cover.Bounds.Width > before.Width + 20);
            Assert.True(cover.Bounds.Height > before.Height + 20);

            s.Editor.HandleKey(Key.Z, ModifierKeys.Control);
            Assert.Equal(before.Width, cover.Bounds.Width, 1);
        });
    }

    [Fact]
    public void Marquee_selects_every_element_it_overlaps()
    {
        Sta(s =>
        {
            var start = s.EmptyPoint();
            s.Drag(start, Width - start.X - 1, Height - start.Y - 1, ModifierKeys.None);

            Assert.Equal(s.Window.Hosts.Count, s.Editor.Document.Selection.Count);
        });
    }

    [Fact]
    public void Ctrl_click_toggles_an_element_in_the_selection()
    {
        Sta(s =>
        {
            var a = s.Window.Hosts[0];
            var b = s.Window.Hosts[1];
            s.Click(Center(a));
            s.Click(Center(b), ModifierKeys.Control);
            Assert.Equal(2, s.Editor.Document.Selection.Count);

            s.Click(Center(b), ModifierKeys.Control);
            Assert.Equal(new[] { a.Element.Id }, s.Editor.Document.Selection);
        });
    }

    [Fact]
    public void Arrow_keys_nudge_by_one_and_shift_by_ten()
    {
        Sta(s =>
        {
            var host = s.Window.Hosts[0];
            s.Click(Center(host));
            var left = host.Bounds.Left;

            Assert.True(s.Editor.HandleKey(Key.Right, ModifierKeys.None));
            Assert.Equal(left + s.Window.Scale, host.Bounds.Left, 1);

            Assert.True(s.Editor.HandleKey(Key.Right, ModifierKeys.Shift));
            Assert.Equal(left + (11 * s.Window.Scale), host.Bounds.Left, 1);
        });
    }

    [Fact]
    public void Delete_duplicate_undo_and_redo_keys_edit_the_layout()
    {
        Sta(s =>
        {
            var layout = s.Config.ActiveLayout!;
            var count = layout.Elements.Count;
            s.Click(Center(s.Window.Hosts[0]));

            Assert.True(s.Editor.HandleKey(Key.D, ModifierKeys.Control));
            Assert.Equal(count + 1, layout.Elements.Count);

            Assert.True(s.Editor.HandleKey(Key.Delete, ModifierKeys.None));
            Assert.Equal(count, layout.Elements.Count);

            Assert.True(s.Editor.HandleKey(Key.Z, ModifierKeys.Control));
            Assert.Equal(count + 1, layout.Elements.Count);

            Assert.True(s.Editor.HandleKey(Key.Y, ModifierKeys.Control));
            Assert.Equal(count, layout.Elements.Count);

            // Ctrl+Shift+Z is the alternate redo chord.
            Assert.True(s.Editor.HandleKey(Key.Z, ModifierKeys.Control));
            Assert.Equal(count + 1, layout.Elements.Count);
            Assert.True(s.Editor.HandleKey(Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
            Assert.Equal(count, layout.Elements.Count);
        });
    }

    [Fact]
    public void Ctrl_A_selects_everything_and_escape_clears_then_requests_exit()
    {
        Sta(s =>
        {
            var exits = 0;
            s.Editor.ExitRequested += () => exits++;

            s.Editor.HandleKey(Key.A, ModifierKeys.Control);
            Assert.Equal(s.Window.Hosts.Count, s.Editor.Document.Selection.Count);

            s.Editor.HandleKey(Key.Escape, ModifierKeys.None);
            Assert.Empty(s.Editor.Document.Selection);
            Assert.Equal(0, exits);

            s.Editor.HandleKey(Key.Escape, ModifierKeys.None);
            Assert.Equal(1, exits);
        });
    }

    [Fact]
    public void Escape_during_a_drag_cancels_it()
    {
        Sta(s =>
        {
            var host = s.Window.Hosts[0];
            var before = host.Bounds;
            var start = Center(host);

            s.Editor.PointerDown(start, ModifierKeys.None);
            s.Editor.PointerMove(new Point(start.X + 90, start.Y + 30), ModifierKeys.Alt);
            Assert.True(s.Editor.IsDragging);

            s.Editor.HandleKey(Key.Escape, ModifierKeys.None);

            Assert.False(s.Editor.IsDragging);
            Assert.Equal(before.Left, host.Bounds.Left, 1);
            Assert.Equal(before.Top, host.Bounds.Top, 1);
        });
    }

    [Fact]
    public void Align_left_lines_up_the_selected_elements()
    {
        Sta(s =>
        {
            s.Editor.HandleKey(Key.A, ModifierKeys.Control);

            s.Editor.Align(AlignMode.Left);

            var lefts = s.Window.Hosts.Select(h => h.Bounds.Left).ToArray();
            Assert.All(lefts, left => Assert.Equal(lefts[0], left, 1));
        });
    }

    [Fact]
    public void Preset_moves_the_selection_to_the_chosen_corner_with_a_margin()
    {
        Sta(s =>
        {
            var host = s.Window.Hosts.First(h => h.Element.Type == ElementType.Cover);
            s.Click(Center(host));

            s.Editor.ApplyPreset(Anchor.TopLeft);

            Assert.Equal(EditorDocument.PresetMargin * s.Window.Scale, host.Bounds.Left, 1);
            Assert.Equal(EditorDocument.PresetMargin * s.Window.Scale, host.Bounds.Top, 1);
        });
    }

    [Fact]
    public void Dispose_clears_the_editing_visuals()
    {
        Sta(s =>
        {
            s.Click(Center(s.Window.Hosts[0]));
            Assert.NotEmpty(s.Window.Adorners.Children);

            s.Editor.Dispose();

            Assert.Empty(s.Window.Adorners.Children);
        });
    }

    // ───────────────────────────── helpers ─────────────────────────────

    private static Point Center(ElementHost host) =>
        new(host.Bounds.Left + (host.Bounds.Width / 2), host.Bounds.Top + (host.Bounds.Height / 2));

    private static void Sta(Action<Session> body) =>
        DisplayMonitorTests.RunSta(() =>
        {
            var session = new Session();
            try
            {
                body(session);
            }
            finally
            {
                session.Dispose();
            }
        });

    internal sealed class Session : IDisposable
    {
        private readonly OverlayClock _clock = new();

        public Session()
        {
            Config = DefaultConfig.Create();
            Window = new OverlayWindow(RendererRegistry.CreateDefault(new CoverImageCache(new HttpClient())));
            Window.Place(new DisplayInfo(@"\\.\DISPLAY1", new LayoutRect(0, 0, Width, Height + 40), new LayoutRect(0, 0, Width, Height), true));
            Relayout();
            var document = new EditorDocument(() => Config.ActiveLayout, SystemClock.Instance);
            Editor = new EditorController(Window, document, Relayout);
        }

        public AppConfig Config { get; }

        public OverlayWindow Window { get; }

        public EditorController Editor { get; }

        public void Relayout()
        {
            var layout = Config.ActiveLayout!;
            Window.Apply(layout, new RenderStyle(ThemeCatalog.Resolve(Config, layout), Config.General));

            // Hosts stay collapsed until they receive a frame; an editing frame shows all of them.
            var dynamics = new DynamicsConfig();
            Window.Tick(_clock.Next(10, editing: true, TrackSnapshot.None, default, dynamics), dynamics);

            // The window is never shown, so lay out its content directly.
            var content = (UIElement)Window.Content;
            content.Measure(new Size(Width, Height));
            content.Arrange(new Rect(0, 0, Width, Height));
            content.UpdateLayout();
            foreach (var host in Window.Hosts)
            {
                host.Reposition();
            }
        }

        public void Click(Point p, ModifierKeys mods = ModifierKeys.None)
        {
            Editor.PointerDown(p, mods);
            Editor.PointerUp(p);
        }

        public void Drag(Point from, double dx, double dy, ModifierKeys mods)
        {
            var to = new Point(from.X + dx, from.Y + dy);
            Editor.PointerDown(from, mods);
            Editor.PointerMove(new Point(from.X + (dx / 2), from.Y + (dy / 2)), mods);
            Editor.PointerMove(to, mods);
            Editor.PointerUp(to);
        }

        /// <summary>A canvas point that no element covers (and is not near any grip).</summary>
        public Point EmptyPoint()
        {
            for (var y = 4.0; y < Height; y += 16)
            {
                for (var x = 4.0; x < Width; x += 16)
                {
                    if (Window.Hosts.All(h => !Near(h.Bounds, x, y)))
                    {
                        return new Point(x, y);
                    }
                }
            }

            throw new InvalidOperationException("Canvas has no free point.");
        }

        public void Dispose()
        {
            Editor.Dispose();
            Window.Close();
        }

        private static bool Near(LayoutRect r, double x, double y) =>
            x >= r.Left - 12 && x <= r.Right + 12 && y >= r.Top - 12 && y <= r.Bottom + 12;
    }
}

public sealed class EditorToolbarTests
{
    [Fact]
    public void Commands_follow_the_selection_and_history()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => { });
            try
            {
                Assert.False(toolbar.UndoButton.IsEnabled);
                Assert.False(toolbar.RedoButton.IsEnabled);
                Assert.False(toolbar.DeleteButton.IsEnabled);
                Assert.False(toolbar.AlignButton.IsEnabled);
                Assert.True(toolbar.AddButton.IsEnabled);
                Assert.True(toolbar.DoneButton.IsEnabled);

                s.Editor.Document.SelectOnly(s.Window.Hosts[0].Element.Id);
                Assert.True(toolbar.DeleteButton.IsEnabled);
                Assert.True(toolbar.DuplicateButton.IsEnabled);
                Assert.True(toolbar.PresetButton.IsEnabled);
                Assert.False(toolbar.AlignButton.IsEnabled);

                s.Editor.Document.SelectAll();
                Assert.True(toolbar.AlignButton.IsEnabled);

                s.Editor.Document.DeleteSelected();
                Assert.True(toolbar.UndoButton.IsEnabled);
                Assert.False(toolbar.DeleteButton.IsEnabled);

                s.Editor.Document.Undo();
                Assert.True(toolbar.RedoButton.IsEnabled);
            }
            finally
            {
                toolbar.Close();
            }
        });
    }

    [Fact]
    public void Done_button_invokes_the_callback()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            using var s = new EditorControllerTests.Session();
            new WindowInteropHelper(s.Window).EnsureHandle();
            var done = 0;
            var toolbar = new EditorToolbarWindow(s.Window, s.Editor, () => done++);
            try
            {
                toolbar.DoneButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

                Assert.Equal(1, done);
            }
            finally
            {
                toolbar.Close();
            }
        });
    }
}
