using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace LyricOverlay.App.Platform;

/// <summary>Windows 11 window effects (acrylic backdrop, rounded corners) with a solid fallback.</summary>
internal static class Dwm
{
    private const int UseImmersiveDarkMode = 20;
    private const int WindowCornerPreference = 33;
    private const int SystemBackdropType = 38;
    private const int CornerRound = 2;
    private const int BackdropAcrylic = 3;
    private const int MinBuild = 22621;

    public static bool SupportsBackdrop => Environment.OSVersion.Version.Build >= MinBuild;

    /// <summary>
    /// Gives <paramref name="window"/> (non-layered, already has an HWND) an acrylic backdrop and
    /// rounded corners. Returns false when unsupported; the caller keeps its solid background.
    /// </summary>
    public static bool ApplyAcrylic(Window window, bool dark)
    {
        if (!SupportsBackdrop)
        {
            return false;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || HwndSource.FromHwnd(hwnd) is not { CompositionTarget: { } target })
        {
            return false;
        }

        try
        {
            var darkMode = dark ? 1 : 0;
            var corner = CornerRound;
            var backdrop = BackdropAcrylic;
            DwmSetWindowAttribute(hwnd, UseImmersiveDarkMode, ref darkMode, sizeof(int));
            DwmSetWindowAttribute(hwnd, WindowCornerPreference, ref corner, sizeof(int));
            if (DwmSetWindowAttribute(hwnd, SystemBackdropType, ref backdrop, sizeof(int)) != 0)
            {
                return false;
            }

            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            if (DwmExtendFrameIntoClientArea(hwnd, ref margins) != 0)
            {
                return false;
            }

            target.BackgroundColor = Colors.Transparent;
            window.Background = Brushes.Transparent;
            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
}
