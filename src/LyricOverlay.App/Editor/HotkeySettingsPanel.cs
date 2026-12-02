using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.Core.Config;

namespace LyricOverlay.App.Editor;

/// <summary>
/// What the inspector needs from the app to edit hotkeys: the current registration problems, a way to save and
/// re-register (returning the new problems), and suspending the live hotkeys while a gesture is being recorded.
/// </summary>
internal sealed record HotkeyBridge(
    Func<IReadOnlyDictionary<HotkeyAction, HotkeyProblem>> Problems,
    Func<IReadOnlyDictionary<HotkeyAction, HotkeyProblem>> Apply,
    Action<bool> SetRecording);

/// <summary>
/// The 热键 section of the global page: one row per action with a click-to-record key box and a clear button.
/// Problems (invalid, duplicate, taken by another program) show in red with the reason as tooltip.
/// </summary>
internal sealed class HotkeySettingsPanel : StackPanel
{
    private const string RecordingText = "请按下组合键…";
    private const string HelpText = "点击按键框后按下新的组合键（需包含 Ctrl、Alt 或 Win；F1–F24 可单独使用），Esc 取消。";
    private static readonly Brush ProblemBrush = new SolidColorBrush(Color.FromRgb(0xE8, 0x48, 0x48));

    private readonly HotkeyConfig _config;
    private readonly HotkeyBridge _bridge;
    private readonly Dictionary<HotkeyAction, (Button Box, TextBlock Message)> _rows = new();
    private readonly TextBlock _status;
    private IReadOnlyDictionary<HotkeyAction, HotkeyProblem> _problems;

    public HotkeySettingsPanel(HotkeyConfig config, HotkeyBridge bridge)
    {
        _config = config;
        _bridge = bridge;
        _problems = bridge.Problems();

        foreach (var action in HotkeyBindings.All)
        {
            Children.Add(BuildRow(action));
        }

        _status = new TextBlock
        {
            Text = HelpText,
            Opacity = 0.6,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 8),
        };
        Children.Add(_status);
        UpdateRows();
    }

    /// <summary>The action whose key box is waiting for a gesture, or null.</summary>
    internal HotkeyAction? Recording { get; private set; }

    /// <summary>The key box shown for <paramref name="action"/> (exposed for tests).</summary>
    internal Button KeyBox(HotkeyAction action) => _rows[action].Box;

    /// <summary>The problem currently shown for <paramref name="action"/>.</summary>
    internal HotkeyProblem ProblemOf(HotkeyAction action) => _problems.GetValueOrDefault(action);

    internal void BeginRecording(HotkeyAction action)
    {
        if (Recording is not null)
        {
            EndRecording();
        }

        Recording = action;
        _bridge.SetRecording(true);
        UpdateRows();
        _rows[action].Box.Focus();
    }

    /// <summary>Stops recording without changing the binding.</summary>
    internal void CancelRecording()
    {
        if (Recording is null)
        {
            return;
        }

        EndRecording();
        UpdateRows();
    }

    /// <summary>
    /// Feeds a key press to the recorder. Returns whether it was consumed (always true while recording, so the
    /// canvas shortcuts never see it). Esc cancels; a lone modifier waits; an invalid combination is rejected
    /// with a hint and recording continues.
    /// </summary>
    internal bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (Recording is not { } action)
        {
            return false;
        }

        if (key == Key.Escape)
        {
            CancelRecording();
            return true;
        }

        if (IsModifierKey(key))
        {
            return true;
        }

        var gesture = new HotkeyGesture(ToModifiers(modifiers), KeyInterop.VirtualKeyFromKey(key));
        if (!gesture.IsValid)
        {
            _status.Text = $"「{gesture}」不能作为热键：{HotkeyBindings.Describe(HotkeyProblem.Invalid)}";
            return true;
        }

        HotkeyBindings.Set(_config, action, gesture.ToString());
        EndRecording();
        Save();
        return true;
    }

    /// <summary>Clears a binding (the action then has no hotkey) and re-registers.</summary>
    internal void Clear(HotkeyAction action)
    {
        CancelRecording();
        HotkeyBindings.Set(_config, action, "");
        Save();
    }

    /// <summary>Releases the recorder when the panel goes away mid-recording.</summary>
    internal void Detach() => CancelRecording();

    private void Save()
    {
        _problems = _bridge.Apply();
        UpdateRows();
    }

    private void EndRecording()
    {
        Recording = null;
        _status.Text = HelpText;
        _bridge.SetRecording(false);
    }

    private UIElement BuildRow(HotkeyAction action)
    {
        var label = new TextBlock
        {
            Text = HotkeyBindings.Label(action),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var box = new Button
        {
            MinWidth = 140,
            Padding = new Thickness(8, 3, 8, 3),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            ToolTip = "点击后按下新的组合键",
        };
        box.Click += (_, _) => BeginRecording(action);
        box.LostKeyboardFocus += (_, _) =>
        {
            if (Recording == action)
            {
                CancelRecording();
            }
        };
        var clear = new Button
        {
            Content = "",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            Focusable = false,
            ToolTip = "清除（不使用热键）",
            Padding = new Thickness(6, 3, 6, 3),
            Margin = new Thickness(4, 0, 0, 0),
        };
        clear.Click += (_, _) => Clear(action);
        var message = new TextBlock
        {
            Foreground = ProblemBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        var grid = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(box, 1);
        Grid.SetColumn(clear, 2);
        grid.Children.Add(label);
        grid.Children.Add(box);
        grid.Children.Add(clear);

        _rows[action] = (box, message);
        return new StackPanel { Children = { grid, message } };
    }

    private void UpdateRows()
    {
        foreach (var (action, (box, message)) in _rows)
        {
            var text = HotkeyBindings.Get(_config, action);
            var problem = _problems.GetValueOrDefault(action);
            box.Content = Recording == action ? RecordingText : text.Length == 0 ? "未设置" : text;
            box.Opacity = Recording != action && text.Length == 0 ? 0.6 : 1;
            if (problem == HotkeyProblem.None || Recording == action)
            {
                box.ClearValue(Control.ForegroundProperty);
                message.Visibility = Visibility.Collapsed;
            }
            else
            {
                box.Foreground = ProblemBrush;
                message.Text = HotkeyBindings.Describe(problem);
                message.Visibility = Visibility.Visible;
            }
        }
    }

    private static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static HotkeyModifiers ToModifiers(ModifierKeys keys)
    {
        var result = HotkeyModifiers.None;
        if (keys.HasFlag(ModifierKeys.Control))
        {
            result |= HotkeyModifiers.Ctrl;
        }

        if (keys.HasFlag(ModifierKeys.Alt))
        {
            result |= HotkeyModifiers.Alt;
        }

        if (keys.HasFlag(ModifierKeys.Shift))
        {
            result |= HotkeyModifiers.Shift;
        }

        if (keys.HasFlag(ModifierKeys.Windows))
        {
            result |= HotkeyModifiers.Win;
        }

        return result;
    }
}
