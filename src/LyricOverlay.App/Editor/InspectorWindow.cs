using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Platform;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.App.Editor;

/// <summary>
/// The element inspector card: a borderless window owned by the overlay (acrylic backdrop, no layered
/// transparency) that sits beside the selection. Rows come from <see cref="InspectorModel"/> through
/// <see cref="InspectorBuilder"/>; a basic area (style presets + the few key parameters) is followed by
/// collapsible advanced groups, with a search box across both. It rebuilds when the selection (or the set of
/// applicable parameters) changes and otherwise just syncs the editors to the document's values.
/// With nothing selected and a config supplied it shows the canvas/global page instead
/// (<see cref="GlobalSchema"/>: connection, lyrics, dynamics, general). Those edits write straight to the
/// <see cref="AppConfig"/> and are not part of the editor's undo history.
/// </summary>
internal sealed class InspectorWindow : Window
{
    private const double CardWidth = 340;
    private const double Gap = 16;
    private const double Edge = 12;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly EditorController _controller;
    private readonly OverlayWindow _overlay;
    private readonly bool _light;
    private readonly InspectorBuilder _builder;
    private readonly AppConfig? _config;
    private readonly Action<ParamSpec>? _globalChanged;
    private readonly Action? _editThemes;
    private readonly HotkeyBridge? _hotkeys;
    private readonly TextBlock _glyph;
    private readonly TextBlock _title;
    private readonly TextBlock _searchHint;
    private readonly StackPanel _body = new() { Margin = new Thickness(12, 0, 12, 12) };
    private readonly HashSet<string> _expanded = new();
    private readonly List<InspectorRow> _rows = new();
    private readonly List<(StylePreset Preset, Border Chip)> _chips = new();
    private string _structure = "";
    private bool _userMoved;
    private readonly DispatcherTimer _dragRefresh = new() { Interval = TimeSpan.FromMilliseconds(100) };

    /// <param name="config">When set, the inspector shows the canvas/global page while nothing is selected.</param>
    /// <param name="globalChanged">Called after a global parameter was written to <paramref name="config"/> and normalised.</param>
    public InspectorWindow(
        OverlayWindow overlay,
        EditorController controller,
        Func<ResolvedTheme> theme,
        AppConfig? config = null,
        Action<ParamSpec>? globalChanged = null,
        Action? editThemes = null,
        HotkeyBridge? hotkeys = null,
        HwinfoBridge? hwinfo = null)
    {
        _overlay = overlay;
        _controller = controller;
        _config = config;
        _globalChanged = globalChanged;
        _editThemes = editThemes;
        _hotkeys = hotkeys;
        _light = SystemTheme.AppsUseLightTheme();
        _builder = new InspectorBuilder(theme, Commit, hwinfo);

        Title = "LyricOverlay 属性";
        Owner = overlay;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = CardWidth;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        MaxHeight = overlay.Display is { } display ? Math.Max(320, display.WorkArea.Height - 2 * Edge) : 720;
        Resources.MergedDictionaries.Add(SystemTheme.FluentDictionary(_light));
        Foreground = new SolidColorBrush(_light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Colors.White);
        Background = new SolidColorBrush(_light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x2B, 0x2B, 0x2B));

        _glyph = new TextBlock
        {
            FontFamily = IconFont,
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        _title = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var header = new Border
        {
            Padding = new Thickness(14, 12, 14, 8),
            Background = Brushes.Transparent,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _glyph, _title } },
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

        SearchBox = new TextBox { Padding = new Thickness(8, 5, 8, 5) };
        _searchHint = new TextBlock
        {
            Text = "搜索参数",
            IsHitTestVisible = false,
            Opacity = 0.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };
        SearchBox.TextChanged += (_, _) =>
        {
            _searchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        };
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && SearchBox.Text.Length > 0)
            {
                SearchBox.Clear();
                e.Handled = true;
            }
        };
        var search = new Grid { Margin = new Thickness(12, 0, 12, 8), Children = { SearchBox, _searchHint } };

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _body,
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(search, 1);
        Grid.SetRow(scroll, 2);
        root.Children.Add(header);
        root.Children.Add(search);
        root.Children.Add(scroll);
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            // The hotkey recorder swallows every key while it waits for a gesture.
            if (HotkeyPanel?.HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers) == true)
            {
                e.Handled = true;
                return;
            }

            // Text boxes, combos and sliders own their keys (arrows, Delete, Ctrl+Z); the rest are canvas shortcuts.
            if (Keyboard.FocusedElement is TextBoxBase or Selector or Slider)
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

        _dragRefresh.Tick += (_, _) =>
        {
            _dragRefresh.Stop();
            Refresh();
        };
        Document.SelectionChanged += OnSelectionChanged;
        Document.ContentChanged += OnContentChanged;
        Closed += (_, _) =>
        {
            _dragRefresh.Stop();
            HotkeyPanel?.Detach();
            Document.SelectionChanged -= OnSelectionChanged;
            Document.ContentChanged -= OnContentChanged;
        };
        Refresh();
    }

    /// <summary>The search box (exposed so tests can type a query).</summary>
    internal TextBox SearchBox { get; }

    /// <summary>The parameter rows currently shown, basic first then advanced, in display order.</summary>
    internal IReadOnlyList<InspectorRow> Rows => _rows;

    /// <summary>The preset chips currently shown (empty with a mixed selection or while searching).</summary>
    internal IReadOnlyList<(StylePreset Preset, Border Chip)> PresetChips => _chips;

    /// <summary>The header text: the element's label, a count for a multi-selection, or a placeholder.</summary>
    internal string HeaderText => _title.Text;

    private EditorDocument Document => _controller.Document;

    private string Query => SearchBox.Text.Trim();

    /// <summary>The 编辑主题… button on the global page (null when not shown).</summary>
    internal Button? EditThemesButton { get; private set; }

    /// <summary>The 热键 section on the global page (null when not shown).</summary>
    internal HotkeySettingsPanel? HotkeyPanel { get; private set; }

    private void OnSelectionChanged()
    {
        Refresh();
        Dispatcher.BeginInvoke(Place, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// A canvas drag changes the document once per mouse move: the card follows the selection on every step,
    /// but its rows are refreshed at most every 100 ms (and once more after the last step).
    /// </summary>
    private void OnContentChanged()
    {
        if (!_controller.IsDragging)
        {
            _dragRefresh.Stop();
            Refresh();
            return;
        }

        Place();
        if (!_dragRefresh.IsEnabled)
        {
            _dragRefresh.Start();
        }
    }

    /// <summary>Rebuilds the rows when the selection or the applicable parameters changed, else syncs values.</summary>
    internal void Refresh()
    {
        var elements = Document.SelectedElements.ToList();
        var page = elements.Count == 0 && _config is not null
            ? InspectorModel.BuildGlobal(_config, Query)
            : InspectorModel.Build(elements, Query);
        UpdateHeader(elements);

        var key = StructureKey(elements, page);
        if (key != _structure)
        {
            _structure = key;
            Rebuild(elements, page);
            return;
        }

        var fields = Flatten(page).ToList();
        for (var i = 0; i < _rows.Count && i < fields.Count; i++)
        {
            _rows[i].Update(fields[i]);
        }

        UpdateChips(elements);
    }

    /// <summary>Routes an editor commit: global specs write to the config, element specs go through the document (undoable).</summary>
    private void Commit(ParamSpec spec, object? value, bool coalesce)
    {
        if (spec.RootType != typeof(AppConfig))
        {
            Document.SetParam(spec.Path, value, coalesce);
            return;
        }

        if (_config is null)
        {
            return;
        }

        spec.SetValue(_config, value);
        ConfigNormalizer.Normalize(_config);
        _globalChanged?.Invoke(spec);
        Refresh();
    }

    private static IEnumerable<InspectorField> Flatten(InspectorPage page)
        => page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields));

    private string StructureKey(IReadOnlyList<Element> elements, InspectorPage page)
        => string.Join(",", elements.Select(e => e.Id))
           + "#" + Query
           + "#" + string.Join("|", page.Basic.Select(f => f.Spec.Path))
           + "#" + string.Join("|", page.Advanced.Select(g => g.Name + ":" + string.Join(",", g.Fields.Select(f => f.Spec.Path))));

    private void UpdateHeader(IReadOnlyList<Element> elements)
    {
        switch (elements.Count)
        {
            case 0:
                _glyph.Text = _config is null ? "" : "";
                _title.Text = _config is null ? "属性" : "画布 / 全局";
                break;
            case 1:
                _glyph.Text = elements[0].Type.Glyph();
                _title.Text = elements[0].Label;
                break;
            default:
                _glyph.Text = "";
                _title.Text = $"已选择 {elements.Count} 个元素";
                break;
        }
    }

    private void Rebuild(IReadOnlyList<Element> elements, InspectorPage page)
    {
        _body.Children.Clear();
        EditThemesButton = null;
        HotkeyPanel?.Detach();
        HotkeyPanel = null;
        _rows.Clear();
        _chips.Clear();

        if (elements.Count == 0 && _config is null)
        {
            _body.Children.Add(Hint("选中画布上的元素后，可在这里调整它的参数。"));
            return;
        }

        var searching = Query.Length > 0;
        var types = elements.Select(e => e.Type).Distinct().ToList();
        if (!searching && types.Count == 1 && StylePresets.For(types[0]) is { Count: > 0 } presets)
        {
            _body.Children.Add(PresetStrip(presets));
            UpdateChips(elements);
        }

        if (page.IsEmpty)
        {
            _body.Children.Add(Hint(searching ? "没有匹配的参数。" : "此元素没有可调整的参数。"));
            return;
        }

        string? section = null;
        foreach (var field in page.Basic)
        {
            if (elements.Count == 0 && field.Spec.Group != section)
            {
                section = field.Spec.Group;
                _body.Children.Add(SectionHeading(section));
            }

            _body.Children.Add(AddRow(field));
        }

        if (elements.Count == 0 && !searching && _editThemes is not null)
        {
            _body.Children.Add(SectionHeading("主题"));
            EditThemesButton = new Button
            {
                Content = "编辑主题…",
                ToolTip = "修改当前布局方案的颜色与字体",
                Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 8),
                Padding = new Thickness(12, 4, 12, 4),
            };
            EditThemesButton.Click += (_, _) => _editThemes();
            _body.Children.Add(EditThemesButton);
        }

        if (elements.Count == 0 && !searching && _hotkeys is not null && _config is not null)
        {
            _body.Children.Add(SectionHeading("热键"));
            HotkeyPanel = new HotkeySettingsPanel(_config.Hotkeys, _hotkeys);
            _body.Children.Add(HotkeyPanel);
        }

        if (page.Advanced.Count == 0)
        {
            return;
        }

        _body.Children.Add(new TextBlock
        {
            Text = "高级",
            Opacity = 0.6,
            Margin = new Thickness(0, 12, 0, 4),
        });
        foreach (var group in page.Advanced)
        {
            var panel = new StackPanel { Margin = new Thickness(4, 2, 0, 6) };
            foreach (var field in group.Fields)
            {
                panel.Children.Add(AddRow(field));
            }

            var expander = new Expander
            {
                Header = group.Name,
                Content = panel,
                IsExpanded = searching || _expanded.Contains(group.Name),
                Margin = new Thickness(0, 0, 0, 2),
            };
            var name = group.Name;
            expander.Expanded += (_, _) => _expanded.Add(name);
            expander.Collapsed += (_, _) => _expanded.Remove(name);
            _body.Children.Add(expander);
        }
    }

    private UIElement AddRow(InspectorField field)
    {
        var row = _builder.Build(field);
        _rows.Add(row);
        return row.Visual;
    }

    private static TextBlock SectionHeading(string text) => new()
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        Opacity = 0.75,
        Margin = new Thickness(0, 10, 0, 2),
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        Opacity = 0.6,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 8, 0, 8),
    };

    private UIElement PresetStrip(IReadOnlyList<StylePreset> presets)
    {
        var strip = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var preset in presets)
        {
            var content = new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = preset.Type.Glyph(),
                        FontFamily = IconFont,
                        FontSize = 18,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                    new TextBlock
                    {
                        Text = preset.Name,
                        FontSize = 12,
                        Margin = new Thickness(0, 4, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                },
            };
            var button = new Button { Content = content, Width = 72, Padding = new Thickness(4, 8, 4, 6), ToolTip = preset.Name };
            var captured = preset;
            button.Click += (_, _) => Document.ApplyStylePreset(captured);
            var chip = new Border
            {
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 6, 6),
                Child = button,
            };
            _chips.Add((preset, chip));
            strip.Children.Add(chip);
        }

        return strip;
    }

    /// <summary>Outlines the presets whose values every selected element already has.</summary>
    private void UpdateChips(IReadOnlyList<Element> elements)
    {
        var accent = new SolidColorBrush(SystemParameters.WindowGlassColor);
        foreach (var (preset, chip) in _chips)
        {
            var active = elements.Count > 0 && elements.All(e => Matches(preset, e));
            chip.BorderBrush = active ? accent : Brushes.Transparent;
        }
    }

    private static bool Matches(StylePreset preset, Element element)
        => preset.Values.All(pair => InspectorModel.SpecFor(element, pair.Key) is { } spec
                                     && InspectorModel.ValueEquals(spec.GetValue(element), pair.Value));

    /// <summary>Puts the card beside the selection (right side first, then left, below, above), clamped to the display's work area.</summary>
    private void Place()
    {
        if (_userMoved || _overlay.Display is not { } display)
        {
            return;
        }

        var area = display.WorkArea;
        var width = ActualWidth > 0 ? ActualWidth : CardWidth;
        var height = ActualHeight > 0 ? ActualHeight : MaxHeight;
        double left;
        double top;
        if (_controller.SelectionScreenBounds() is { } bounds)
        {
            left = bounds.Right + Gap;
            top = bounds.Top;
            if (left + width > area.Right - Edge)
            {
                left = bounds.Left - Gap - width;
            }

            if (left < area.Left + Edge)
            {
                // Neither side has room (a very wide selection): go below or above it, else dock to the right edge.
                left = bounds.Right - width;
                if (area.Bottom - Edge - (bounds.Bottom + Gap) >= height)
                {
                    top = bounds.Bottom + Gap;
                }
                else if (bounds.Top - Gap - (area.Top + Edge) >= height)
                {
                    top = bounds.Top - Gap - height;
                }
                else
                {
                    left = area.Right - Edge - width;
                }
            }
        }
        else
        {
            left = area.Right - Edge - width;
            top = area.Top + Edge;
        }

        Left = Math.Clamp(left, area.Left + Edge, Math.Max(area.Left + Edge, area.Right - Edge - width));
        Top = Math.Clamp(top, area.Top + Edge, Math.Max(area.Top + Edge, area.Bottom - Edge - height));
    }
}
