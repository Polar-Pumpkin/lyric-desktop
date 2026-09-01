using System.Runtime.InteropServices;
using System.Windows;

namespace LyricOverlay.App;

/// <summary>
/// One display in WPF window-coordinate space. All geometry is in DIPs of the system DPI
/// (the app is system-DPI aware): a full-screen window placed at <see cref="Bounds"/>'s
/// Left/Top with the given size lands exactly on the display.
/// </summary>
internal readonly record struct ScreenInfo(
    string DeviceName,
    Rect Bounds,
    Rect WorkingArea,
    bool IsPrimary);

/// <summary>
/// Enumerates displays and converts their rectangles into the DIP space WPF windows use.
/// Replaces WinForms <see cref="System.Windows.Forms.Screen"/>, which mixes physical and
/// virtualized pixels for a system-DPI-aware process and pushed the overlay off-screen on
/// mixed-DPI setups. Enumeration runs on a per-monitor-aware thread so GetMonitorInfo
/// returns physical rectangles for every display; converting by the system DPI then yields
/// the uniform coordinate space WPF windows live in.
/// </summary>
internal sealed class DisplayEnumerator
{
    private const long Pmv2AwarenessContext = -4;

    private readonly List<ScreenInfo> _screens = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT clipRect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clipRect, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    /// <summary>All active displays, in WPF window DIPs (system-DPI scale).</summary>
    public static ScreenInfo[] GetScreens()
    {
        ScreenInfo[] result = Array.Empty<ScreenInfo>();
        var thread = new Thread(() =>
        {
            var previous = SetThreadDpiAwarenessContext(new IntPtr(Pmv2AwarenessContext));
            try
            {
                result = Enumerate();
            }
            finally
            {
                if (previous != IntPtr.Zero)
                {
                    SetThreadDpiAwarenessContext(previous);
                }
            }
        });
        thread.Start();
        thread.Join();
        return result;
    }

    private static ScreenInfo[] Enumerate()
    {
        var systemDpi = GetDpiForSystem();
        if (systemDpi == 0)
        {
            systemDpi = 96;
        }

        var enumerator = new DisplayEnumerator();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, enumerator.MonitorEnumCallback, IntPtr.Zero);
        GC.KeepAlive(enumerator);
        return enumerator._screens.Select(screen => ToDipScreenInfo(screen, systemDpi)).ToArray();
    }

    private bool MonitorEnumCallback(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT clipRect, IntPtr data)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), DeviceName = "" };
        if (GetMonitorInfo(hMonitor, ref info))
        {
            _screens.Add(new ScreenInfo(
                NormalizeDeviceName(info.DeviceName),
                ToRect(info.Monitor),
                ToRect(info.Work),
                (info.Flags & 1) != 0));
        }

        return true;
    }

    private static string NormalizeDeviceName(string deviceName)
    {
        return deviceName.StartsWith(@"\\.\", StringComparison.Ordinal)
            ? deviceName
            : $@"\\.\{deviceName}";
    }

    private static ScreenInfo ToDipScreenInfo(ScreenInfo screen, uint systemDpi)
    {
        var scale = 96.0 / systemDpi;
        return screen with
        {
            Bounds = Scale(screen.Bounds, scale),
            WorkingArea = Scale(screen.WorkingArea, scale),
        };
    }

    private static Rect Scale(Rect rect, double scale)
        => new(rect.X * scale, rect.Y * scale, rect.Width * scale, rect.Height * scale);

    private static Rect ToRect(RECT rect)
        => new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
}
