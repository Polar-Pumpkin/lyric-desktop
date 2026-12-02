using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Platform;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Theming;
using T = LyricOverlay.Core.Config.Theme.TokenNames;

namespace LyricOverlay.App.Editor;

/// <summary>
/// Theme editor card: shows the theme the active layout uses and lets the user edit its color and font tokens.
/// Built-in themes are read-only (the card says so and offers 另存为); user themes can be edited, renamed and
/// deleted. Every change goes through <see cref="LayoutActions"/>, which applies it to the overlay and saves it.
/// </summary>
internal sealed class ThemeEditorWindow : Window
{
    private const double CardWidth = 320;
    private const double Edge = 12;
    private const double TopOffset = 96;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly OverlayWindow _overlay;
    private readonly LayoutActions _actions;
    private readonly bool _light;
    private readonly StackPanel _body = new() { Margin = new Thickness(14, 2, 14, 12) };
    private readonly List<string> _pickerIds = [];
    private readonly Dictionary<string, ColorField> _colors = new();
    private readonly Dictionary<string, ComboBox> _fonts = new();
    private string _structureKey = "\0";
    private bool _quiet;
    private bool _userMoved;

    public ThemeEditorWindow(OverlayWindow overlay, LayoutActions actions)
    {
        _overlay = overlay;
        _actions = actions;
        _light = SystemTheme.AppsUseLightTheme();

        Title = "LyricOverlay 主题编辑";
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
            ToolTip = "关闭主题编辑",
            Focusable = false,
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        CloseButton.Click += (_, _) => Close();

        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "", FontFamily = IconFont, FontSize = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "主题编辑", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var headerGrid = new Grid();
        headerGrid.Children.Add(title);
        headerGrid.Children.Add(CloseButton);
        var header = new Border { Padding = new Thickness(14, 10, 8, 6), Background = Brushes.Transparent, Child = headerGrid };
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

        ThemePicker = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ToolTip = "当前布局方案使用的主题" };
        ThemePicker.SelectionChanged += (_, _) =>
        {
            if (!_quiet && ThemePicker.SelectedIndex >= 0 && ThemePicker.SelectedIndex < _pickerIds.Count)
            {
                _actions.AssignTheme(_pickerIds[ThemePicker.SelectedIndex]);
            }
        };
        var pickerRow = new StackPanel { Margin = new Thickness(14, 2, 14, 8), Children = { ThemePicker } };

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Children = { pickerRow, _body } },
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
            // Esc closes the card; typing in a field is left alone.
            if (e.Key == Key.Escape && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase)
            {
                Close();
                e.Handled = true;
            }
        };
        SourceInitialized += (_, _) => Dwm.ApplyAcrylic(this, !_light);
        Loaded += (_, _) => Place();
        SizeChanged += (_, _) => Place();

        _actions.Changed += Refresh;
        Closed += (_, _) => _actions.Changed -= Refresh;
        Refresh();
    }

    internal Button CloseButton { get; }

    /// <summary>Chooses the theme the active layout uses.</summary>
    internal ComboBox ThemePicker { get; }

    /// <summary>Color editors by token name (empty until built).</summary>
    internal IReadOnlyDictionary<string, ColorField> ColorFields => _colors;

    /// <summary>Font pickers by token name.</summary>
    internal IReadOnlyDictionary<string, ComboBox> FontBoxes => _fonts;

    internal Button? SaveAsButton { get; private set; }

    internal Button? RenameButton { get; private set; }

    internal Button? DeleteButton { get; private set; }

    /// <summary>The theme being edited: the one the active layout uses.</summary>
    internal Theme Current
        => ThemeCatalog.Find(_actions.Active?.ThemeId, _actions.Config.Themes);

    /// <summary>True while the edited theme is a built-in one (all editors disabled).</summary>
    internal bool ReadOnly => ThemeCatalog.IsBuiltIn(Current.Id);

    /// <summary>Re-reads the config: rebuilds the editors when the theme or theme list changed, otherwise syncs values.</summary>
    internal void Refresh()
    {
        var all = ThemeCatalog.All(_actions.Config.Themes);
        var theme = Current;
        var key = string.Join("|", all.Select(t => $"{t.Id}:{t.Name}")) + "#" + theme.Id;

        _quiet = true;
        try
        {
            if (key != _structureKey)
            {
                _structureKey = key;
                Rebuild(all, theme);
            }

            foreach (var (token, field) in _colors)
            {
                var value = TokenValue(theme, token);
                if (!string.Equals(field.Text, value, StringComparison.OrdinalIgnoreCase))
                {
                    field.Text = value;
                }
            }

            foreach (var (token, combo) in _fonts)
            {
                SelectFont(combo, TokenValue(theme, token));
            }
        }
        finally
        {
            _quiet = false;
        }
    }

    private void Rebuild(IReadOnlyList<Theme> all, Theme theme)
    {
        _pickerIds.Clear();
        ThemePicker.Items.Clear();
        foreach (var t in all)
        {
            _pickerIds.Add(t.Id);
            ThemePicker.Items.Add(ThemeCatalog.IsBuiltIn(t.Id) ? t.Name : $"{t.Name}（自定义）");
        }

        ThemePicker.SelectedIndex = _pickerIds.FindIndex(id => string.Equals(id, theme.Id, StringComparison.OrdinalIgnoreCase));

        var readOnly = ThemeCatalog.IsBuiltIn(theme.Id);
        _body.Children.Clear();
        _colors.Clear();
        _fonts.Clear();

        _body.Children.Add(new TextBlock
        {
            Text = readOnly ? "内置主题只读。点击「另存为」复制成自己的主题后即可修改。" : "修改会立即应用到当前布局方案。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7,
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 10),
        });

        foreach (var (token, label) in InspectorBuilder.ColorTokens)
        {
            var field = new ColorField { IsEnabled = !readOnly, VerticalAlignment = VerticalAlignment.Center };
            var captured = token;
            field.ColorCommitted += (_, _) =>
            {
                if (!_quiet)
                {
                    _actions.SetThemeToken(theme.Id, captured, field.Text);
                }
            };
            _colors[token] = field;
            _body.Children.Add(Row(label, field));
        }

        foreach (var (token, label) in new[] { (T.Font, "字体"), (T.ChineseFont, "中文字体") })
        {
            var combo = new ComboBox
            {
                IsEnabled = !readOnly,
                MaxDropDownHeight = 280,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            foreach (var name in InspectorBuilder.SystemFonts.Value)
            {
                combo.Items.Add(name);
            }

            var captured = token;
            combo.SelectionChanged += (_, _) =>
            {
                if (!_quiet && combo.SelectedItem is string name)
                {
                    _actions.SetThemeToken(theme.Id, captured, name);
                }
            };
            _fonts[token] = combo;
            _body.Children.Add(Row(label, combo));
        }

        SaveAsButton = ActionButton("另存为…", () => _actions.SaveThemeAs(theme));
        RenameButton = ActionButton("重命名", () => _actions.RenameTheme(theme.Id));
        DeleteButton = ActionButton("删除", () => _actions.DeleteTheme(theme.Id));
        RenameButton.IsEnabled = !readOnly;
        DeleteButton.IsEnabled = !readOnly;
        _body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { SaveAsButton, RenameButton, DeleteButton },
        });
    }

    private static string TokenValue(Theme theme, string token)
        => theme.Tokens.TryGetValue(token, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : ThemeCatalog.Default.Tokens.GetValueOrDefault(token, "");

    private static void SelectFont(ComboBox combo, string family)
    {
        var index = -1;
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (string.Equals(combo.Items[i] as string, family, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0 && family.Length > 0)
        {
            // A family that is not installed on this machine: keep it visible and selected.
            combo.Items.Add(family);
            index = combo.Items.Count - 1;
        }

        if (combo.SelectedIndex != index)
        {
            combo.SelectedIndex = index;
        }
    }

    private static UIElement Row(string label, FrameworkElement editor)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
        Grid.SetColumn(editor, 1);
        editor.HorizontalAlignment = editor is ComboBox ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        grid.Children.Add(text);
        grid.Children.Add(editor);
        return grid;
    }

    private static Button ActionButton(string text, Action action)
    {
        var button = new Button { Content = text, MinWidth = 72, Margin = new Thickness(0, 0, 8, 0), Focusable = false };
        button.Click += (_, _) => action();
        return button;
    }

    private void Place()
    {
        if (_userMoved || _overlay.Display is not { } display)
        {
            return;
        }

        var area = display.WorkArea;
        var height = ActualHeight > 0 ? ActualHeight : MaxHeight;
        MaxHeight = Math.Max(240, area.Height - TopOffset - Edge);
        Left = area.Left + Edge;
        Top = Math.Clamp(area.Top + TopOffset, area.Top + Edge, Math.Max(area.Top + Edge, area.Bottom - Edge - height));
    }
}
