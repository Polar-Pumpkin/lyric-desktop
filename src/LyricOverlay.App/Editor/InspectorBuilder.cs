using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Theming;
using T = LyricOverlay.Core.Config.Theme.TokenNames;

namespace LyricOverlay.App.Editor;

/// <summary>One inspector row: label + editor. <see cref="Update"/> syncs it to a new value without committing.</summary>
internal sealed class InspectorRow
{
    public required ParamSpec Spec { get; init; }

    public required FrameworkElement Visual { get; init; }

    /// <summary>The value editor control (Slider, CheckBox, ComboBox, TextBox, ColorField or parts panel).</summary>
    public required FrameworkElement Editor { get; init; }

    public required Action<InspectorField> Update { get; init; }
}

/// <summary>
/// Builds a control for each <see cref="InspectorField"/> from its <see cref="ParamSpec.Editor"/>.
/// Edits go through <c>commit(spec, value, coalesce)</c>; slider drags pass <c>coalesce: true</c> so one
/// drag is one undo step. Programmatic <see cref="InspectorRow.Update"/> never commits.
/// </summary>
internal sealed class InspectorBuilder
{
    private const double LabelWidth = 84;

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    internal static readonly Lazy<IReadOnlyList<string>> SystemFonts = new(() =>
        Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList());

    internal static readonly (string Token, string Label)[] ColorTokens =
    {
        (T.Text, "文字"), (T.TextSecondary, "次要文字"), (T.Accent, "强调色"),
        (T.KaraokeFill, "已唱"), (T.KaraokeRemaining, "未唱"), (T.Shadow, "阴影"),
    };

    private readonly Func<ResolvedTheme> _theme;
    private readonly Action<ParamSpec, object?, bool> _commit;

    public InspectorBuilder(Func<ResolvedTheme> theme, Action<ParamSpec, object?, bool> commit)
    {
        _theme = theme;
        _commit = commit;
    }

    public InspectorRow Build(InspectorField field)
    {
        var spec = field.Spec;
        var (editor, update) = spec.Editor switch
        {
            ParamEditor.Slider => BuildSlider(spec),
            ParamEditor.Toggle => BuildToggle(spec),
            ParamEditor.Choice => BuildChoice(spec),
            ParamEditor.Color => BuildColor(spec),
            ParamEditor.Font => BuildFont(spec),
            ParamEditor.Text => BuildText(spec),
            ParamEditor.Parts => BuildParts(spec),
            _ => BuildNumber(spec),
        };

        var label = new TextBlock
        {
            Text = spec.Label,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 8, 0),
        };
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(editor, 1);
        grid.Children.Add(label);
        grid.Children.Add(editor);

        void Sync(InspectorField f)
        {
            label.ToolTip = f.Mixed ? "所选元素的值不同，修改后将统一" : null;
            update(f);
        }

        Sync(field);
        return new InspectorRow { Spec = spec, Visual = grid, Editor = editor, Update = Sync };
    }

    private int _suppress;

    private bool Quiet => _suppress > 0;

    /// <summary>Runs <paramref name="action"/> with user-edit handlers muted (programmatic sync).</summary>
    private void Silently(Action action)
    {
        _suppress++;
        try
        {
            action();
        }
        finally
        {
            _suppress--;
        }
    }

    private static double ToDouble(object? value)
        => value is null ? 0 : Convert.ToDouble(value, CultureInfo.InvariantCulture);

    private static string FormatNumber(double value, double? step)
        => value.ToString(step is < 1 ? "0.###" : "0.##", CultureInfo.InvariantCulture);

    private static bool TryParseNumber(string text, out double value)
        => double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
           || double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value);

    private static double Snap(double value, ParamSpec spec)
    {
        if (spec.Step is not > 0)
        {
            return value;
        }

        var snapped = Math.Round(value / spec.Step.Value) * spec.Step.Value;
        return Math.Round(snapped, 4);
    }

    // ---- editors ----

    private (FrameworkElement, Action<InspectorField>) BuildNumber(ParamSpec spec)
    {
        var box = new TextBox { MinWidth = 84, HorizontalAlignment = HorizontalAlignment.Left };
        var shown = "";
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(box);
        if (spec.Unit.Length > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = spec.Unit,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Opacity = 0.6,
            });
        }

        void Commit()
        {
            if (Quiet || box.Text == shown)
            {
                return;
            }

            if (TryParseNumber(box.Text, out var number))
            {
                _commit(spec, number, false);
            }
            else
            {
                box.Text = shown;
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.Escape)
            {
                box.Text = shown;
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => Commit();

        return (panel, f => Silently(() =>
        {
            shown = f.Mixed ? "" : FormatNumber(ToDouble(f.Value), spec.Step);
            box.Text = shown;
        }));
    }

    private (FrameworkElement, Action<InspectorField>) BuildSlider(ParamSpec spec)
    {
        var min = spec.Min ?? 0;
        var max = spec.Max ?? 1;
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            SmallChange = spec.Step ?? (max - min) / 100,
            LargeChange = (spec.Step ?? (max - min) / 100) * 5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var percent = min == 0 && max == 1;
        var readout = new TextBlock
        {
            Width = 44,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };

        string Format(double v) => percent
            ? $"{Math.Round(v * 100):0}%"
            : FormatNumber(v, spec.Step) + spec.Unit;

        slider.ValueChanged += (_, e) =>
        {
            readout.Text = Format(e.NewValue);
            if (!Quiet)
            {
                // Continuous drags share one coalesce key so the whole gesture is one undo step.
                _commit(spec, Snap(e.NewValue, spec), true);
            }
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(readout, 1);
        grid.Children.Add(slider);
        grid.Children.Add(readout);

        return (grid, f => Silently(() =>
        {
            slider.Value = Math.Clamp(ToDouble(f.Value), min, max);
            readout.Text = f.Mixed ? "—" : Format(slider.Value);
        }));
    }

    private (FrameworkElement, Action<InspectorField>) BuildToggle(ParamSpec spec)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, IsThreeState = false };
        box.Click += (_, _) => _commit(spec, box.IsChecked == true, false);
        return (box, f => Silently(() => box.IsChecked = f.Mixed ? null : f.Value is true));
    }

    private (FrameworkElement, Action<InspectorField>) BuildChoice(ParamSpec spec)
    {
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var options = new List<(object Value, string Label)>();
        if (spec.ValueType.IsEnum)
        {
            options.AddRange(EnumLabels.Options(spec.ValueType));
        }
        else if (spec.Allowed is { } allowed)
        {
            options.AddRange(allowed.Select(v => ((object)v, FormatNumber(v, null) + spec.Unit)));
        }

        foreach (var (_, label) in options)
        {
            combo.Items.Add(label);
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (!Quiet && combo.SelectedIndex >= 0)
            {
                _commit(spec, options[combo.SelectedIndex].Value, false);
            }
        };

        return (combo, f => Silently(() =>
        {
            var index = -1;
            if (!f.Mixed && f.Value is not null)
            {
                index = spec.ValueType.IsEnum
                    ? options.FindIndex(o => Equals(o.Value, f.Value))
                    : NearestIndex(options, ToDouble(f.Value));
            }

            combo.SelectedIndex = index;
        }));
    }

    private static int NearestIndex(List<(object Value, string Label)> options, double value)
    {
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < options.Count; i++)
        {
            var distance = Math.Abs(ToDouble(options[i].Value) - value);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }

    private (FrameworkElement, Action<InspectorField>) BuildColor(ParamSpec spec)
    {
        var field = new ColorField { VerticalAlignment = VerticalAlignment.Center };
        var link = new ComboBox
        {
            Width = 76,
            Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "跟随主题颜色，或使用自定义颜色",
        };
        link.Items.Add("自定义");
        foreach (var (_, label) in ColorTokens)
        {
            link.Items.Add(label);
        }

        field.ColorCommitted += (_, _) =>
        {
            if (!Quiet)
            {
                _commit(spec, field.Text, false);
            }
        };
        link.SelectionChanged += (_, _) =>
        {
            if (Quiet || link.SelectedIndex < 0)
            {
                return;
            }

            if (link.SelectedIndex == 0)
            {
                // "Custom": freeze the currently displayed color as a literal.
                _commit(spec, field.Text, false);
            }
            else
            {
                _commit(spec, ResolvedTheme.Token(ColorTokens[link.SelectedIndex - 1].Token), false);
            }
        };

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(field);
        panel.Children.Add(link);

        return (panel, f => Silently(() =>
        {
            var raw = f.Value as string ?? "";
            field.Text = _theme().Resolve(raw, "#FFFFFFFF");
            var index = 0;
            if (ResolvedTheme.IsToken(raw))
            {
                index = Array.FindIndex(ColorTokens, t => string.Equals(ResolvedTheme.Token(t.Token), raw, StringComparison.OrdinalIgnoreCase)) + 1;
            }

            link.SelectedIndex = index;
        }));
    }

    private (FrameworkElement, Action<InspectorField>) BuildFont(ParamSpec spec)
    {
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 280 };
        var values = new List<string>();

        void Add(string value, string label)
        {
            values.Add(value);
            combo.Items.Add(label);
        }

        Add(ResolvedTheme.Token(T.Font), "主题字体");
        Add(ResolvedTheme.Token(T.ChineseFont), "主题中文字体");
        foreach (var name in SystemFonts.Value)
        {
            Add(name, name);
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (!Quiet && combo.SelectedIndex >= 0)
            {
                _commit(spec, values[combo.SelectedIndex], false);
            }
        };

        return (combo, f => Silently(() =>
        {
            var raw = f.Value as string ?? "";
            var index = f.Mixed ? -1 : values.FindIndex(v => string.Equals(v, raw, StringComparison.OrdinalIgnoreCase));
            if (index < 0 && !f.Mixed && raw.Length > 0)
            {
                // A font name that is not installed on this machine: keep it selectable.
                Add(raw, raw);
                index = values.Count - 1;
            }

            combo.SelectedIndex = index;
        }));
    }

    private (FrameworkElement, Action<InspectorField>) BuildText(ParamSpec spec)
    {
        var box = new TextBox();
        var shown = "";

        void Commit()
        {
            if (!Quiet && box.Text != shown)
            {
                _commit(spec, box.Text, false);
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.Escape)
            {
                box.Text = shown;
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => Commit();

        return (box, f => Silently(() =>
        {
            shown = f.Mixed ? "" : f.Value as string ?? "";
            box.Text = shown;
        }));
    }

    private (FrameworkElement, Action<InspectorField>) BuildParts(ParamSpec spec)
    {
        var panel = new StackPanel();
        var rows = new StackPanel();
        var current = new List<Part>();
        var kinds = EnumLabels.Options(typeof(PartKind)).ToList();
        var placements = EnumLabels.Options(typeof(PartPlacement)).ToList();

        void Commit() => _commit(spec, current.Select(p => new Part(p.Kind, p.Placement)).ToList(), false);

        void Rebuild()
        {
            rows.Children.Clear();
            for (var i = 0; i < current.Count; i++)
            {
                var index = i;
                var part = current[i];
                var kind = new ComboBox { MinWidth = 96 };
                foreach (var (_, label) in kinds)
                {
                    kind.Items.Add(label);
                }

                kind.SelectedIndex = kinds.FindIndex(k => Equals(k.Value, part.Kind));
                kind.SelectionChanged += (_, _) =>
                {
                    if (!Quiet && kind.SelectedIndex >= 0)
                    {
                        current[index] = new Part((PartKind)kinds[kind.SelectedIndex].Value, current[index].Placement);
                        Commit();
                    }
                };

                var placement = new ComboBox { MinWidth = 72, Margin = new Thickness(6, 0, 0, 0) };
                foreach (var (_, label) in placements)
                {
                    placement.Items.Add(label);
                }

                placement.SelectedIndex = placements.FindIndex(p => Equals(p.Value, part.Placement));
                placement.SelectionChanged += (_, _) =>
                {
                    if (!Quiet && placement.SelectedIndex >= 0)
                    {
                        current[index] = new Part(current[index].Kind, (PartPlacement)placements[placement.SelectedIndex].Value);
                        Commit();
                    }
                };

                var remove = new Button
                {
                    Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 11 },
                    ToolTip = "移除此部件",
                    Margin = new Thickness(6, 0, 0, 0),
                    Padding = new Thickness(6, 4, 6, 4),
                };
                remove.Click += (_, _) =>
                {
                    current.RemoveAt(index);
                    Silently(Rebuild);
                    Commit();
                };

                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                row.Children.Add(kind);
                row.Children.Add(placement);
                row.Children.Add(remove);
                rows.Children.Add(row);
            }
        }

        var add = new Button
        {
            Content = "添加部件",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 3, 10, 3),
        };
        add.Click += (_, _) =>
        {
            current.Add(new Part(PartKind.Elapsed, PartPlacement.Bottom));
            Silently(Rebuild);
            Commit();
        };

        panel.Children.Add(rows);
        panel.Children.Add(add);

        return (panel, f => Silently(() =>
        {
            var parts = f.Value as IEnumerable<Part> ?? Array.Empty<Part>();
            var next = parts.Select(p => new Part(p.Kind, p.Placement)).ToList();
            var same = next.Count == current.Count
                && next.Zip(current, (a, b) => a.Kind == b.Kind && a.Placement == b.Placement).All(x => x);
            if (!same || rows.Children.Count != next.Count)
            {
                current = next;
                Rebuild();
            }
        }));
    }
}
