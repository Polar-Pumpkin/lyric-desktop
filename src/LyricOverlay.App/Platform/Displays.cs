using System.Runtime.InteropServices;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.App.Platform;

/// <summary>
/// Enumerates monitors in the coordinate space WPF windows use. The app is system-DPI aware,
/// so every rectangle is in DIPs of the system DPI: a window placed at <see cref="DisplayInfo.Bounds"/>
/// covers that monitor exactly. Enumeration runs on a per-monitor-aware thread so
/// GetMonitorInfo returns physical pixels for every monitor, then converts by the system DPI
/// (WinForms <c>Screen</c> mixes physical and virtualized pixels on mixed-DPI setups).
/// </summary>
internal static class Displays
{
    private static readonly IntPtr PerMonitorAwareV2 = new(-4);

    /// <summary>All active monitors. Never empty: falls back to a 1920×1080 primary.</summary>
    public static IReadOnlyList<DisplayInfo> GetAll()
    {
        IReadOnlyList<DisplayInfo> result = Array.Empty<DisplayInfo>();
        var thread = new Thread(() =>
        {
            var previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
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

        return result.Count > 0
            ? result
            : new[] { new DisplayInfo(@"\\.\DISPLAY1", new LayoutRect(0, 0, 1920, 1080), new LayoutRect(0, 0, 1920, 1040), true) };
    }

    /// <summary>Cursor position in the same DIP space as <see cref="GetAll"/>, or null if unavailable.</summary>
    public static (double X, double Y)? CursorPosition()
    {
        if (!GetPhysicalCursorPos(out var point))
        {
            return null;
        }

        var dpi = GetDpiForSystem();
        var scale = 96.0 / (dpi == 0 ? 96 : dpi);
        return (point.X * scale, point.Y * scale);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetPhysicalCursorPos(out POINT point);

    private static List<DisplayInfo> Enumerate()
    {
        var dpi = GetDpiForSystem();
        var scale = 96.0 / (dpi == 0 ? 96 : dpi);
        var displays = new List<DisplayInfo>();

        bool Callback(IntPtr monitor, IntPtr hdc, ref RECT clip, IntPtr data)
        {
            var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>(), DeviceName = "" };
            if (GetMonitorInfo(monitor, ref info))
            {
                displays.Add(new DisplayInfo(
                    NormalizeName(info.DeviceName),
                    ToRect(info.Monitor, scale),
                    ToRect(info.Work, scale),
                    (info.Flags & MONITORINFOF_PRIMARY) != 0));
            }

            return true;
        }

        MonitorEnumProc proc = Callback;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
        GC.KeepAlive(proc);
        return displays;
    }

    internal static string NormalizeName(string name)
        => name.StartsWith(@"\\.\", StringComparison.Ordinal) ? name : $@"\\.\{name}";

    private static LayoutRect ToRect(RECT r, double scale)
        => new(r.Left * scale, r.Top * scale, (r.Right - r.Left) * scale, (r.Bottom - r.Top) * scale);

    private const uint MONITORINFOF_PRIMARY = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT clip, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();
}
