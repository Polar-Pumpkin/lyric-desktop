using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.App.Overlay;

namespace LyricOverlay.App.Editor;

/// <summary>
/// Color editor for the edit panel: a hex text box with a live swatch, plus a popup
/// holding a preset palette, an opacity slider and a preview — nobody has to hand-type
/// color codes anymore, but they still can. Enter or focus-loss commits a valid hex
/// string (invalid input reverts to the last valid value); palette clicks and opacity
/// changes commit immediately and raise <see cref="ColorCommitted"/>. Property sync goes
/// through the <see cref="Text"/> setter, which updates the swatch without committing.
/// Colors keep the config's canonical 8-digit hex form (#AARRGGBB).
/// </summary>
public sealed class ColorField : StackPanel
{
    private static readonly string[] Palette =
    {
        "#FFFFFFFF", "#FFDDDDDD", "#FFAAAAAA", "#FF777777",
        "#FF444444", "#FF000000", "#FFE8D5B5", "#FFB5C8E8",
        "#FFFF0000", "#FFFF6600", "#FFFFCC00", "#FF33CC33",
        "#FF00B0C8", "#FF2288FF", "#FF8833FF", "#FFFF3399",
        "#FFAA5500", "#FF007744", "#FF003377", "#FF552277",
        "#FF331100", "#FF113311", "#FF001133", "#FF221122",
    };

    private readonly TextBox _box;
    private readonly Border _swatch;
    private readonly Popup _popup;
    private readonly Slider _alphaSlider;
    private readonly Border _preview;
    private string _lastValid = "#FFFFFFFF";
    private bool _suppressCommit;

    /// <summary>Raised after the text changed to a valid color through user interaction.</summary>
    public event EventHandler? ColorCommitted;

    public ColorField()
    {
        Orientation = Orientation.Horizontal;
        _box = new TextBox { Width = 112 };
        _box.KeyDown += OnBoxKeyDown;
        _box.LostFocus += (_, _) => CommitEdit();
        _swatch = BuildSwatch();

        _alphaSlider = new Slider
        {
            Minimum = 0,
            Maximum = 255,
            Value = 255,
            Width = 160,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _alphaSlider.ValueChanged += OnAlphaChanged;
        _preview = new Border
        {
            Width = 48,
            Height = 20,
            CornerRadius = new CornerRadius(3),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };

        var popupContent = new StackPanel { Margin = new Thickness(10) };
        popupContent.Children.Add(BuildPaletteGrid());
        popupContent.Children.Add(new TextBlock
        {
            Text = "不透明度",
            Foreground = Brushes.White,
            FontSize = 11,
            Margin = new Thickness(0, 10, 0, 2),
        });
        var alphaRow = new StackPanel { Orientation = Orientation.Horizontal };
        alphaRow.Children.Add(_alphaSlider);
        alphaRow.Children.Add(_preview);
        popupContent.Children.Add(alphaRow);

        _popup = new Popup
        {
            PlacementTarget = _swatch,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x22, 0x22, 0x33)),
                CornerRadius = new CornerRadius(6),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00)),
                BorderThickness = new Thickness(1),
                Child = popupContent,
            },
        };

        Children.Add(_box);
        Children.Add(_swatch);
        UpdateSwatch();
    }

    /// <summary>The current hex color text. Setting it syncs the swatch silently (panel load path).</summary>
    public string Text
    {
        get => _box.Text;
        set
        {
            _suppressCommit = true;
            try
            {
                _box.Text = value;
                if (RenderKit.TryParseColor(value, out _))
                {
                    _lastValid = value;
                }
            }
            finally
            {
                _suppressCommit = false;
            }

            UpdateSwatch();
        }
    }

    private Border BuildSwatch()
    {
        var swatch = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(8, 0, 0, 0),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            ToolTip = "点击打开取色面板",
        };
        swatch.MouseLeftButtonDown += (_, _) =>
        {
            SyncAlphaFromText();
            _popup.IsOpen = !_popup.IsOpen;
        };
        return swatch;
    }

    private UniformGrid BuildPaletteGrid()
    {
        var grid = new UniformGrid { Columns = 8 };
        foreach (var hex in Palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var cell = new Border
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(3),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(color),
                Cursor = Cursors.Hand,
                ToolTip = hex,
            };
            cell.MouseLeftButtonDown += (_, _) =>
            {
                SetCommitted(hex);
                _popup.IsOpen = false;
            };
            grid.Children.Add(cell);
        }

        return grid;
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        CommitEdit();
        e.Handled = true;
    }

    private void OnAlphaChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressCommit || !RenderKit.TryParseColor(_box.Text, out var color))
        {
            return;
        }

        color.A = (byte)Math.Round(e.NewValue);
        _preview.Background = new SolidColorBrush(color);
        SetCommitted(color.ToString());
    }

    /// <summary>Syncs the alpha slider and preview to the current text without committing.</summary>
    private void SyncAlphaFromText()
    {
        if (!RenderKit.TryParseColor(_box.Text, out var color))
        {
            return;
        }

        _suppressCommit = true;
        try
        {
            _alphaSlider.Value = color.A;
        }
        finally
        {
            _suppressCommit = false;
        }

        _preview.Background = new SolidColorBrush(color);
    }

    private void CommitEdit()
    {
        var value = _box.Text?.Trim();
        if (string.Equals(value, _lastValid, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!RenderKit.TryParseColor(value, out var color))
        {
            _box.Text = _lastValid;
            UpdateSwatch();
            return;
        }

        SetCommitted(color.ToString());
    }

    private void SetCommitted(string hex)
    {
        _box.Text = hex;
        _lastValid = hex;
        UpdateSwatch();
        if (!_suppressCommit)
        {
            ColorCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateSwatch()
    {
        if (RenderKit.TryParseColor(_box.Text, out var color))
        {
            _swatch.Background = new SolidColorBrush(color);
            _lastValid = _box.Text;
        }
    }
}
