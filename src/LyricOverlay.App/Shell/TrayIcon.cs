using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LyricOverlay.App.Platform;
using Forms = System.Windows.Forms;

namespace LyricOverlay.App.Shell;

/// <summary>
/// Tray icon. WinForms supplies only the NotifyIcon; the menu is a WPF ContextMenu so it gets
/// the Fluent style and follows the system light/dark mode (Application.ThemeMode = System).
/// The menu is rebuilt from <see cref="TrayMenu.Build"/> every time it opens.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const string AppName = "LyricOverlay";

    private readonly Func<TrayMenuState> _state;
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly System.Drawing.Icon _icon;
    private Window? _host;
    private ContextMenu? _menu;

    public TrayIcon(Func<TrayMenuState> state)
    {
        _state = state;
        _icon = CreateIcon();
        _notifyIcon = new Forms.NotifyIcon { Icon = _icon, Text = AppName, Visible = true };
        _notifyIcon.MouseUp += (_, e) =>
        {
            if (e.Button is Forms.MouseButtons.Right or Forms.MouseButtons.Left)
            {
                ShowMenu();
            }
        };
    }

    /// <summary>Raised on the UI thread when a menu command is chosen.</summary>
    public event EventHandler<(TrayCommand Command, string? Argument)>? Invoked;

    public void ShowBalloon(string message, int milliseconds = 3000)
        => _notifyIcon.ShowBalloonTip(milliseconds, AppName, message, Forms.ToolTipIcon.Info);

    public void ShowMenu()
    {
        if (_menu?.IsOpen == true)
        {
            return;
        }

        // A WPF popup only closes on outside clicks while the app is foreground, so the menu
        // is anchored to an invisible tool window that is activated first.
        _host ??= CreateHost();
        _host.Show();
        _host.Activate();
        SetForegroundWindow(new WindowInteropHelper(_host).Handle);

        _menu = new ContextMenu
        {
            Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint,
            PlacementTarget = _host,
        };
        // Rebuilt per open, so the menu always matches the current light/dark mode.
        _menu.Resources.MergedDictionaries.Add(SystemTheme.FluentDictionary(SystemTheme.AppsUseLightTheme()));
        foreach (var item in TrayMenu.Build(_state()))
        {
            _menu.Items.Add(ToControl(item));
        }

        var cursor = Forms.Control.MousePosition;
        var scale = 96.0 / DpiOf(_host);
        _menu.HorizontalOffset = cursor.X * scale;
        _menu.VerticalOffset = cursor.Y * scale;
        _menu.Closed += (_, _) => _host?.Hide();
        _menu.IsOpen = true;
    }

    private object ToControl(TrayMenuItem item)
    {
        if (item.IsSeparator)
        {
            return new Separator();
        }

        var control = new MenuItem
        {
            Header = item.Header,
            InputGestureText = item.Gesture ?? "",
            IsChecked = item.IsChecked && item.Children is null,
            Icon = item.Glyph is null
                ? null
                : new TextBlock { Text = item.Glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14 },
        };

        if (item.Children is { } children)
        {
            foreach (var child in children)
            {
                control.Items.Add(ToControl(child));
            }

            control.IsEnabled = children.Count > 0;
        }
        else if (item.Command is { } command)
        {
            control.Click += (_, _) => Invoked?.Invoke(this, (command, item.Argument));
        }

        return control;
    }

    private static Window CreateHost() => new()
    {
        WindowStyle = WindowStyle.None,
        ResizeMode = ResizeMode.NoResize,
        ShowInTaskbar = false,
        ShowActivated = true,
        AllowsTransparency = true,
        Background = Brushes.Transparent,
        Width = 1,
        Height = 1,
        Left = -32000,
        Top = -32000,
        Topmost = true,
        Title = "LyricOverlay.TrayHost",
    };

    private static double DpiOf(Visual visual) => VisualTreeHelper.GetDpi(visual).PixelsPerInchX;

    /// <summary>Draws the tray icon (accent tile + music note) instead of shipping an .ico.</summary>
    private static System.Drawing.Icon CreateIcon()
    {
        const int size = 64;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var tile = new LinearGradientBrush(Color.FromRgb(0x5B, 0x8D, 0xEF), Color.FromRgb(0xA8, 0x5C, 0xF0), 45);
            dc.DrawRoundedRectangle(tile, null, new Rect(2, 2, size - 4, size - 4), 14, 14);
            var note = new FormattedText(
                ((char)0xEC4F).ToString(),
                System.Globalization.CultureInfo.InvariantCulture,
                System.Windows.FlowDirection.LeftToRight,
                new Typeface("Segoe Fluent Icons, Segoe MDL2 Assets"),
                38,
                Brushes.White,
                1.0);
            dc.DrawText(note, new Point((size - note.Width) / 2, (size - note.Height) / 2));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        using var gdi = new System.Drawing.Bitmap(stream);
        var handle = gdi.GetHicon();
        try
        {
            return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
        _menu?.SetCurrentValue(ContextMenu.IsOpenProperty, false);
        _host?.Close();
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
