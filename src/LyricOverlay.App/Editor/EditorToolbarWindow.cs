using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Platform;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.App.Editor;

/// <summary>
/// Floating command strip shown while editing: add element, undo/redo, duplicate/delete, align,
/// layer order, position presets and "done". A plain (non-layered) window owned by the overlay so
/// DWM can draw an acrylic backdrop and rounded corners behind it.
/// </summary>
internal sealed class EditorToolbarWindow : Window
{
    private const double TopOffset = 56;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly EditorController _controller;
    private readonly OverlayWindow _overlay;
    private readonly bool _light;
    private readonly Action _done;

    public EditorToolbarWindow(OverlayWindow overlay, EditorController controller, Action done)
    {
        _overlay = overlay;
        _controller = controller;
        _done = done;
        _light = SystemTheme.AppsUseLightTheme();

        Title = "LyricOverlay 编辑工具条";
        Owner = overlay;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Resources.MergedDictionaries.Add(SystemTheme.FluentDictionary(_light));
        Foreground = new SolidColorBrush(_light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Colors.White);
        Background = new SolidColorBrush(_light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x2B, 0x2B, 0x2B));

        AddButton = Tool("", "添加元素", "添加元素", ShowAddMenu);
        UndoButton = Tool("", null, "撤销 (Ctrl+Z)", () => Document.Undo());
        RedoButton = Tool("", null, "重做 (Ctrl+Y)", () => Document.Redo());
        DuplicateButton = Tool("", null, "复制 (Ctrl+D)", () => Document.DuplicateSelected());
        DeleteButton = Tool("", null, "删除 (Delete)", () => Document.DeleteSelected());
        AlignButton = Tool("", "对齐", "对齐与分布", ShowAlignMenu);
        LayerButton = Tool("", "层级", "调整层级", ShowLayerMenu);
        LayersButton = Tool("", "图层", "图层面板：选择、显示/隐藏、重命名、拖动排序", ToggleLayerPanel);
        PresetButton = Tool("", "位置", "移到预设位置", ShowPresetMenu);
        DoneButton = Tool("", "完成", "完成编辑 (Esc)", () => _done());

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6, 8, 6) };
        foreach (var child in new UIElement[]
        {
            AddButton, Separator(), UndoButton, RedoButton, Separator(), DuplicateButton, DeleteButton,
            Separator(), AlignButton, LayerButton, PresetButton, LayersButton, Separator(), DoneButton,
        })
        {
            row.Children.Add(child);
        }

        Content = new Border { Child = row };
        MouseLeftButtonDown += (_, e) =>
        {
            // Buttons mark their own mouse-down as handled, so only the strip background reaches here.
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                }
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (_controller.HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
            {
                e.Handled = true;
            }
        };
        SourceInitialized += (_, _) => Dwm.ApplyAcrylic(this, !_light);
        Loaded += (_, _) => PlaceTopCenter();

        Document.SelectionChanged += Refresh;
        Document.ContentChanged += Refresh;
        Closed += (_, _) =>
        {
            Document.SelectionChanged -= Refresh;
            Document.ContentChanged -= Refresh;
            LayerPanel?.Close();
        };
        Refresh();
    }

    internal Button AddButton { get; }

    internal Button UndoButton { get; }

    internal Button RedoButton { get; }

    internal Button DuplicateButton { get; }

    internal Button DeleteButton { get; }

    internal Button AlignButton { get; }

    internal Button LayerButton { get; }

    internal Button LayersButton { get; }

    /// <summary>The layer panel while it is open, otherwise null.</summary>
    internal LayerPanelWindow? LayerPanel { get; private set; }

    internal Button PresetButton { get; }

    internal Button DoneButton { get; }

    private EditorDocument Document => _controller.Document;

    /// <summary>Enables each command according to the document's current state.</summary>
    internal void Refresh()
    {
        var state = EditorCommandState.From(Document);
        UndoButton.IsEnabled = state.CanUndo;
        RedoButton.IsEnabled = state.CanRedo;
        DuplicateButton.IsEnabled = state.HasSelection;
        DeleteButton.IsEnabled = state.HasSelection;
        LayerButton.IsEnabled = state.HasSelection;
        PresetButton.IsEnabled = state.HasSelection;
        AlignButton.IsEnabled = state.CanAlign;
    }

    private void ToggleLayerPanel()
    {
        if (LayerPanel is { } open)
        {
            open.Close();
            return;
        }

        var panel = new LayerPanelWindow(_overlay, _controller);
        panel.Closed += (_, _) =>
        {
            if (LayerPanel == panel)
            {
                LayerPanel = null;
            }
        };
        LayerPanel = panel;
        panel.Show();
    }

    private void PlaceTopCenter()
    {
        var area = _overlay.Display?.WorkArea;
        if (area is null)
        {
            return;
        }

        Left = area.Value.Left + Math.Max(0, (area.Value.Width - ActualWidth) / 2);
        Top = area.Value.Top + TopOffset;
    }

    // ───────────────────────────── menus ─────────────────────────────

    private void ShowAddMenu()
    {
        var menu = NewMenu(AddButton);
        foreach (var type in ElementCatalog.All)
        {
            menu.Items.Add(Item(type.DisplayName(), () => Document.Add(type), type.Glyph()));
        }

        menu.IsOpen = true;
    }

    private void ShowAlignMenu()
    {
        var state = EditorCommandState.From(Document);
        var menu = NewMenu(AlignButton);
        foreach (var (mode, name, glyph) in new[]
        {
            (AlignMode.Left, "左对齐", ""),
            (AlignMode.CenterHorizontal, "水平居中", ""),
            (AlignMode.Right, "右对齐", ""),
            (AlignMode.Top, "顶部对齐", ""),
            (AlignMode.Middle, "垂直居中", ""),
            (AlignMode.Bottom, "底部对齐", ""),
        })
        {
            menu.Items.Add(Item(name, () => _controller.Align(mode), glyph, state.CanAlign));
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("水平等距分布", () => _controller.Distribute(true), "", state.CanDistribute));
        menu.Items.Add(Item("垂直等距分布", () => _controller.Distribute(false), "", state.CanDistribute));
        menu.IsOpen = true;
    }

    private void ShowLayerMenu()
    {
        var menu = NewMenu(LayerButton);
        menu.Items.Add(Item("置于顶层", () => Document.MoveLayer(LayerMove.ToFront)));
        menu.Items.Add(Item("上移一层", () => Document.MoveLayer(LayerMove.Forward)));
        menu.Items.Add(Item("下移一层", () => Document.MoveLayer(LayerMove.Backward)));
        menu.Items.Add(Item("置于底层", () => Document.MoveLayer(LayerMove.ToBack)));
        menu.IsOpen = true;
    }

    private void ShowPresetMenu()
    {
        var menu = NewMenu(PresetButton);
        foreach (var (anchor, name) in new[]
        {
            (Anchor.TopLeft, "左上"), (Anchor.Top, "顶部居中"), (Anchor.TopRight, "右上"),
            (Anchor.Left, "左侧居中"), (Anchor.Center, "正中"), (Anchor.Right, "右侧居中"),
            (Anchor.BottomLeft, "左下"), (Anchor.Bottom, "底部居中"), (Anchor.BottomRight, "右下"),
        })
        {
            menu.Items.Add(Item(name, () => _controller.ApplyPreset(anchor)));
        }

        menu.IsOpen = true;
    }

    private static ContextMenu NewMenu(Button target) => new()
    {
        PlacementTarget = target,
        Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
    };

    private static MenuItem Item(string header, Action action, string? glyph = null, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        if (glyph is not null)
        {
            item.Icon = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 14 };
        }

        item.Click += (_, _) => action();
        return item;
    }

    // ───────────────────────────── widgets ─────────────────────────────

    private Button Tool(string glyph, string? label, string tip, Action action)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock
        {
            Text = glyph,
            FontFamily = IconFont,
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
        });
        if (label is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        var button = new Button
        {
            Content = content,
            ToolTip = tip,
            Focusable = false,
            MinWidth = 36,
            Height = 34,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(2, 0, 2, 0),
        };
        button.Click += (_, _) => action();
        return button;
    }

    private Border Separator() => new()
    {
        Width = 1,
        Margin = new Thickness(6, 6, 6, 6),
        Background = new SolidColorBrush(_light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(48, 255, 255, 255)),
    };
}
