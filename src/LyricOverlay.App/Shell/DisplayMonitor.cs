using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using LyricOverlay.Core.Layout;
using Microsoft.Win32;

namespace LyricOverlay.App.Shell;

/// <summary>
/// Watches for monitor changes (resolution, scaling, plug/unplug, taskbar moves) and raises
/// <see cref="Changed"/> once per burst with the new monitor list. Sources: SystemEvents,
/// WM_DISPLAYCHANGE / WM_SETTINGCHANGE(SPI_SETWORKAREA) on a hidden top-level window (message-only
/// windows don't receive those broadcasts), and WM_DPICHANGED on any attached window.
/// </summary>
internal sealed class DisplayMonitor : IDisposable
{
    public static readonly TimeSpan DefaultSettleDelay = TimeSpan.FromMilliseconds(300);

    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_DPICHANGED = 0x02E0;
    private const int SPI_SETWORKAREA = 0x002F;

    private readonly Func<IReadOnlyList<DisplayInfo>> _enumerate;
    private readonly DispatcherTimer _settle;
    private readonly List<HwndSource> _hooked = new();
    private HwndSource? _listener;
    private bool _started;

    public DisplayMonitor(Func<IReadOnlyList<DisplayInfo>> enumerate, TimeSpan? settleDelay = null)
    {
        _enumerate = enumerate;
        Current = enumerate();
        _settle = new DispatcherTimer { Interval = settleDelay ?? DefaultSettleDelay };
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            Refresh();
        };
    }

    /// <summary>The monitor list as of the last refresh.</summary>
    public IReadOnlyList<DisplayInfo> Current { get; private set; }

    /// <summary>Raised on the UI thread when the monitor list actually changed.</summary>
    public event EventHandler<IReadOnlyList<DisplayInfo>>? Changed;

    /// <summary>Starts listening. Must be called on the UI thread.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        SystemEvents.DisplaySettingsChanged += OnSystemDisplaySettingsChanged;
        _listener = new HwndSource(new HwndSourceParameters("LyricOverlay.DisplayMonitor")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        });
        _listener.AddHook(Hook);
    }

    /// <summary>Also listen to WM_DPICHANGED on this window (sent only to windows on the affected monitor).</summary>
    public void Attach(Window window)
    {
        void HookSource()
        {
            if (PresentationSource.FromVisual(window) is HwndSource source && !_hooked.Contains(source))
            {
                source.AddHook(Hook);
                _hooked.Add(source);
            }
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            HookSource();
        }
        else
        {
            window.SourceInitialized += (_, _) => HookSource();
        }

        window.Closed += (_, _) =>
        {
            if (PresentationSource.FromVisual(window) is HwndSource source)
            {
                source.RemoveHook(Hook);
                _hooked.Remove(source);
            }
        };
    }

    /// <summary>Queues a refresh after the settle delay; repeated calls within the delay coalesce.</summary>
    public void Invalidate()
    {
        _settle.Stop();
        _settle.Start();
    }

    /// <summary>Re-enumerates now. Returns true (and raises <see cref="Changed"/>) when anything differs.</summary>
    public bool Refresh()
    {
        var next = _enumerate();
        if (SameDisplays(Current, next))
        {
            return false;
        }

        Current = next;
        Changed?.Invoke(this, next);
        return true;
    }

    internal static bool SameDisplays(IReadOnlyList<DisplayInfo> a, IReadOnlyList<DisplayInfo> b)
        => a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second);

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_DISPLAYCHANGE:
            case WM_DPICHANGED:
            case WM_SETTINGCHANGE when wParam.ToInt32() == SPI_SETWORKAREA:
                Invalidate();
                break;
        }

        return IntPtr.Zero;
    }

    private void OnSystemDisplaySettingsChanged(object? sender, EventArgs e)
        => _settle.Dispatcher.BeginInvoke(Invalidate);

    public void Dispose()
    {
        _settle.Stop();
        if (_started)
        {
            SystemEvents.DisplaySettingsChanged -= OnSystemDisplaySettingsChanged;
        }

        foreach (var source in _hooked)
        {
            source.RemoveHook(Hook);
        }

        _hooked.Clear();
        _listener?.RemoveHook(Hook);
        _listener?.Dispose();
        _listener = null;
    }
}
