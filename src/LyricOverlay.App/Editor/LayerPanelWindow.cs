using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Platform;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;

namespace LyricOverlay.App.Editor;

/// <summary>
/// Small card listing the active layout's elements front-most first. Each row selects its element,
/// toggles its visibility, renames it on double-click and can be dragged to a new z-order position.
/// A plain owned window (like the toolbar and inspector) so DWM can draw acrylic behind it.
/// </summary>
internal sealed class LayerPanelWindow : Window
{
    private const double CardWidth = 264;
    private const double Edge = 12;
    private const double TopOffset = 56;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly EditorController _controller;
    private readonly OverlayWindow _overlay;
    private readonly bool _light;
    private readonly StackPanel _list = new();
    private readonly List<LayerRow> _rows = [];
    private readonly Brush _selectedBrush;
    private readonly Brush _indicatorBrush;
    private string _structureKey = "\0";
    private string? _pressedId;
    private Point _pressPoint;
    private bool _dragging;
    private int _dropGap = -1;

    public LayerPanelWindow(OverlayWindow overlay, EditorController controller)
    {
        _overlay = overlay;
        _controller = controller;
        _light = SystemTheme.AppsUseLightTheme();
        _selectedBrush = new SolidColorBrush(_light ? Color.FromArgb(0x30, 0x00, 0x78, 0xD4) : Color.FromArgb(0x55, 0x4C, 0xA0, 0xFF));
        _indicatorBrush = new SolidColorBrush(_light ? Color.FromRgb(0x00, 0x78, 0xD4) : Color.FromRgb(0x60, 0xCD, 0xFF));

        Title = "LyricOverlay 图层";
        Owner = overlay;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = CardWidth;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Resources.MergedDictionaries.Add(SystemTheme.FluentDictionary(_light));
        Foreground = new SolidColorBrush(_light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Colors.White);
        Background = new SolidColorBrush(_light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x2B, 0x2B, 0x2B));

        CloseButton = new Button
        {
            Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 12 },
            ToolTip = "关闭图层面板",
            Focusable = false,
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        CloseButton.Click += (_, _) => Close();

        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "", FontFamily = IconFont, FontSize = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "图层", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var headerGrid = new Grid();
        headerGrid.Children.Add(title);
        headerGrid.Children.Add(CloseButton);
        CloseButton.HorizontalAlignment = HorizontalAlignment.Right;
        var header = new Border
        {
            Padding = new Thickness(14, 10, 8, 6),
            Background = Brushes.Transparent,
            Child = headerGrid,
        };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed)
            {
                return;
            }

            try
            {
                var (left, top) = (Left, Top);
                DragMove();
                _userMoved |= Left != left || Top != top;
            }
            catch (InvalidOperationException)
            {
            }
        };

        _list.Margin = new Thickness(8, 0, 8, 10);
        _list.Background = Brushes.Transparent;
        _list.MouseMove += OnListMouseMove;
        _list.MouseLeftButtonUp += (_, _) => FinishPress(commit: true);
        _list.LostMouseCapture += (_, _) => FinishPress(commit: false);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _list,
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(scroll, 1);
        root.Children.Add(header);
        root.Children.Add(scroll);
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            // The rename box owns its keys; everything else is a canvas shortcut.
            if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)
            {
                return;
            }

            if (_controller.HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
            {
                e.Handled = true;
            }
        };
        SourceInitialized += (_, _) => Dwm.ApplyAcrylic(this, !_light);
        Loaded += (_, _) => Place();
        SizeChanged += (_, _) => Place();

        Document.SelectionChanged += Refresh;
        Document.ContentChanged += Refresh;
        Closed += (_, _) =>
        {
            Document.SelectionChanged -= Refresh;
            Document.ContentChanged -= Refresh;
        };
        Refresh();
    }

    /// <summary>Closes the panel (title-bar button).</summary>
    internal Button CloseButton { get; }

    /// <summary>One entry per element, front-most first.</summary>
    internal IReadOnlyList<LayerRow> Rows => _rows;

    /// <summary>The rename box while a row is being renamed, otherwise null.</summary>
    internal TextBox? RenameBox { get; private set; }

    private bool _userMoved;

    private EditorDocument Document => _controller.Document;

    /// <summary>Number of gaps before <paramref name="y"/>: rows whose vertical midpoint lies above it.</summary>
    internal static int GapAt(IReadOnlyList<double> midpoints, double y)
    {
        var gap = 0;
        foreach (var mid in midpoints)
        {
            if (mid < y)
            {
                gap++;
            }
        }

        return gap;
    }

    /// <summary>
    /// Moves element <paramref name="id"/> to <paramref name="gap"/>, a position between display rows
    /// (0 = above the front-most row, row count = below the back-most). Returns whether the order changed.
    /// </summary>
    internal bool DropAt(string id, int gap)
    {
        var from = _rows.FindIndex(r => r.Id == id);
        return from >= 0 && Document.MoveLayerTo(id, LayerOrder.DropIndex(_rows.Count, from, gap));
    }

    /// <summary>Swaps the row's name for an edit box; Enter or focus loss commits, Esc cancels.</summary>
    internal void BeginRename(string id)
    {
        EndRename(commit: true);
        var row = _rows.Find(r => r.Id == id);
        if (row is null || Document.Find(id) is not { } element)
        {
            return;
        }

        var box = new TextBox
        {
            Text = element.Label,
            Padding = new Thickness(4, 2, 4, 2),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var done = false;
        void Finish(bool commit)
        {
            if (done)
            {
                return;
            }

            done = true;
            if (RenameBox == box)
            {
                RenameBox = null;
            }

            if (commit)
            {
                // A name equal to the default label is the same as no custom name.
                var text = box.Text.Trim();
                Document.Rename(id, text == element.Label ? element.Name ?? "" : text);
            }

            Rebuild();
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape)
            {
                Finish(e.Key == Key.Enter);
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => Finish(commit: true);
        _renameFinish = Finish;
        RenameBox = box;
        row.NameHost.Child = box;
        box.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
    }

    private Action<bool>? _renameFinish;

    private void EndRename(bool commit)
    {
        var finish = _renameFinish;
        _renameFinish = null;
        finish?.Invoke(commit);
    }

    private void Refresh()
    {
        if (Document.Layout is not { } layout)
        {
            return;
        }

        var key = string.Join('\u001f', layout.Elements.Select(e => $"{e.Id}\u001e{e.Label}\u001e{e.Visible}"));
        if (key != _structureKey)
        {
            _structureKey = key;
            Rebuild();
        }
        else
        {
            SyncSelection();
        }
    }

    private void Rebuild()
    {
        _renameFinish = null;
        RenameBox = null;
        _rows.Clear();
        _list.Children.Clear();
        if (Document.Layout is not { } layout || layout.Elements.Count == 0)
        {
            _list.Children.Add(new TextBlock
            {
                Text = "画布上还没有元素，点工具条的“添加元素”。",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.65,
                Margin = new Thickness(8, 4, 8, 4),
            });
            return;
        }

        for (var i = layout.Elements.Count - 1; i >= 0; i--)
        {
            var row = BuildRow(layout.Elements[i]);
            _rows.Add(row);
            _list.Children.Add(row.Border);
        }

        SyncSelection();
    }

    private LayerRow BuildRow(Element element)
    {
        var id = element.Id;
        var icon = new TextBlock
        {
            Text = element.Type.Glyph(),
            FontFamily = IconFont,
            FontSize = 15,
            Width = 24,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = element.Visible ? 0.9 : 0.4,
        };
        var name = new TextBlock
        {
            Text = element.Label,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = element.Visible ? 1 : 0.45,
            ToolTip = $"{element.Type.DisplayName()}（{id}）· 双击重命名，拖动调整层级",
        };
        var nameHost = new Border { Child = name, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        var eye = new Button
        {
            Content = new TextBlock { Text = element.Visible ? "" : "", FontFamily = IconFont, FontSize = 14 },
            ToolTip = element.Visible ? "隐藏元素" : "显示元素",
            Focusable = false,
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Opacity = element.Visible ? 1 : 0.55,
        };
        eye.Click += (_, _) => Document.SetVisible(id, !(Document.Find(id)?.Visible ?? true));

        var grid = new Grid { Margin = new Thickness(6, 0, 2, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(nameHost, 1);
        Grid.SetColumn(eye, 2);
        grid.Children.Add(icon);
        grid.Children.Add(nameHost);
        grid.Children.Add(eye);

        // The insertion indicator is a coloured top/bottom edge, so showing it never shifts the layout.
        var border = new Border
        {
            Height = 38,
            CornerRadius = new CornerRadius(4),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0, 2, 0, 2),
            Background = Brushes.Transparent,
            Child = grid,
        };
        border.MouseLeftButtonDown += (_, e) => OnRowPressed(id, border, e);
        return new LayerRow(id, border, nameHost, eye);
    }

    private void OnRowPressed(string id, Border row, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            BeginRename(id);
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Document.Toggle(id);
        }
        else
        {
            Document.SelectOnly(id);
        }

        _pressedId = id;
        _pressPoint = e.GetPosition(_list);
        _dragging = false;
        _list.CaptureMouse();
        e.Handled = true;
    }

    private void OnListMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedId is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var point = e.GetPosition(_list);
        if (!_dragging)
        {
            if (Math.Abs(point.Y - _pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            _dragging = true;
        }

        var mids = _rows
            .Select(r => r.Border.TranslatePoint(new Point(0, r.Border.ActualHeight / 2), _list).Y)
            .ToList();
        ShowIndicator(GapAt(mids, point.Y));
    }

    private void FinishPress(bool commit)
    {
        var id = _pressedId;
        var gap = _dropGap;
        var dragged = _dragging;
        _pressedId = null;
        _dragging = false;
        ShowIndicator(-1);
        if (_list.IsMouseCaptured)
        {
            _list.ReleaseMouseCapture();
        }

        if (commit && dragged && id is not null && gap >= 0)
        {
            DropAt(id, gap);
        }
    }

    private void ShowIndicator(int gap)
    {
        _dropGap = gap;
        for (var i = 0; i < _rows.Count; i++)
        {
            var thickness = new Thickness(0, 2, 0, 2);
            var border = _rows[i].Border;
            var top = gap == i;
            var bottom = gap == _rows.Count && i == _rows.Count - 1;
            border.BorderBrush = Brushes.Transparent;
            if (top || bottom)
            {
                border.BorderBrush = _indicatorBrush;
                border.BorderThickness = top ? new Thickness(0, 2, 0, 0) : new Thickness(0, 0, 0, 2);
            }
            else
            {
                border.BorderThickness = thickness;
            }
        }
    }

    private void SyncSelection()
    {
        foreach (var row in _rows)
        {
            row.Border.Background = Document.IsSelected(row.Id) ? _selectedBrush : Brushes.Transparent;
        }
    }

    private void Place()
    {
        if (_userMoved || _overlay.Display is not { } display)
        {
            return;
        }

        var area = display.WorkArea;
        Left = area.Left + Edge;
        Top = area.Top + TopOffset;
        MaxHeight = Math.Max(160, area.Height - TopOffset - Edge);
    }

    /// <summary>A rendered layer row: its element id and the parts tests and drag logic address.</summary>
    internal sealed record LayerRow(string Id, Border Border, Border NameHost, Button EyeButton);
}
