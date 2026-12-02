using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace LyricOverlay.App.Shell;

/// <summary>
/// Tracks the foreground window's process and whether it is fullscreen, for the 智能显隐 rules.
/// Foreground switches come from <c>SetWinEventHook(EVENT_SYSTEM_FOREGROUND)</c>; a slow timer
/// re-checks fullscreen because a window can go fullscreen without changing focus (F11, video players).
/// Windows of this process are ignored (the last foreign state is kept), so opening the tray menu
/// or the editor doesn't flash the overlay back over a fullscreen game.
/// </summary>
internal sealed class ForegroundMonitor : IDisposable
{
    private static readonly TimeSpan RecheckInterval = TimeSpan.FromSeconds(1);

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    private readonly WinEventProc _proc;
    private readonly DispatcherTimer _timer;
    private readonly int _ownPid = Environment.ProcessId;
    private IntPtr _hook;
    private IntPtr _hwnd;
    private uint _pid;

    public ForegroundMonitor()
    {
        _proc = OnWinEvent;
        _timer = new DispatcherTimer { Interval = RecheckInterval };
        _timer.Tick += (_, _) => Refresh(GetForegroundWindow());
    }

    /// <summary>Foreground executable name without <c>.exe</c>, or null when unknown.</summary>
    public string? ProcessName { get; private set; }

    public bool IsFullscreen { get; private set; }

    /// <summary>Starts watching. Must be called on a thread with a message loop (the UI thread).</summary>
    public void Start()
    {
        if (_hook != IntPtr.Zero)
        {
            return;
        }

        _hook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        _timer.Start();
        Refresh(GetForegroundWindow());
    }

    public void Dispose()
    {
        _timer.Stop();
        if (_hook != IntPtr.Zero)
        {
            UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        => Refresh(hwnd);

    private void Refresh(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == _ownPid)
        {
            return;
        }

        if (hwnd != _hwnd || pid != _pid)
        {
            _hwnd = hwnd;
            _pid = pid;
            ProcessName = NameOf(pid);
        }

        IsFullscreen = !IsShellWindow(hwnd) && CoversMonitor(hwnd);
    }

    private static string? NameOf(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>The desktop and taskbar are never "fullscreen apps".</summary>
    private static bool IsShellWindow(IntPtr hwnd)
    {
        if (hwnd == GetShellWindow() || hwnd == GetDesktopWindow())
        {
            return true;
        }

        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    /// <summary>
    /// Exclusive D3D fullscreen per <c>SHQueryUserNotificationState</c>, or a visible, non-minimized
    /// window whose rectangle covers its whole monitor (borderless fullscreen, F11, video players).
    /// </summary>
    private static bool CoversMonitor(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return false;
        }

        if (SHQueryUserNotificationState(out var state) == 0 && state == QUNS_RUNNING_D3D_FULL_SCREEN)
        {
            return true;
        }

        if (!GetWindowRect(hwnd, out var window))
        {
            return false;
        }

        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        var screen = info.Monitor;
        return window.Left <= screen.Left
               && window.Top <= screen.Top
               && window.Right >= screen.Right
               && window.Bottom >= screen.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc proc, uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
