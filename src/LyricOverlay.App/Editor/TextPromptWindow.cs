using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.App.Platform;

namespace LyricOverlay.App.Editor;

/// <summary>
/// Small modal dialog asking for one line of text (new layout name, rename…). Enter accepts, Esc cancels.
/// <see cref="Result"/> is the trimmed text, or null when cancelled or left blank.
/// </summary>
internal sealed class TextPromptWindow : Window
{
    private readonly TextBox _box;

    public TextPromptWindow(Window? owner, string title, string label, string initial)
    {
        var light = SystemTheme.AppsUseLightTheme();
        Title = title;
        Owner = owner;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.ToolWindow;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        Topmost = true;
        Resources.MergedDictionaries.Add(SystemTheme.FluentDictionary(light));
        Foreground = new SolidColorBrush(light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Colors.White);
        Background = new SolidColorBrush(light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x2B, 0x2B, 0x2B));

        _box = new TextBox { Text = initial, Width = 260, MaxLength = 60, Margin = new Thickness(0, 6, 0, 0) };
        OkButton = new Button { Content = "确定", MinWidth = 72, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        CancelButton = new Button { Content = "取消", MinWidth = 72, IsCancel = true };
        OkButton.Click += (_, _) =>
        {
            Result = _box.Text.Trim() is { Length: > 0 } text ? text : null;
            DialogResult = Result is not null;
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { OkButton, CancelButton },
        };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Children = { new TextBlock { Text = label }, _box, buttons },
        };

        Loaded += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }

    internal TextBox Box => _box;

    internal Button OkButton { get; }

    internal Button CancelButton { get; }

    /// <summary>The accepted text, null when cancelled.</summary>
    public string? Result { get; private set; }
}
