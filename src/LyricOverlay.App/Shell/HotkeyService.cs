using System.Runtime.InteropServices;
using System.Windows.Interop;
using LyricOverlay.Core.Config;

namespace LyricOverlay.App.Shell;

/// <summary>
/// Registers the configured global hotkeys with <c>RegisterHotKey</c> on a hidden message window and raises
/// <see cref="Pressed"/> on <c>WM_HOTKEY</c>. Invalid, duplicated or already-taken gestures are skipped and
/// reported through <see cref="Problems"/>; nothing here throws for a bad hotkey.
/// </summary>
internal sealed class HotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int IdBase = 0x4C30;

    private readonly HwndSource _listener;
    private readonly HashSet<HotkeyAction> _registered = new();
    private Dictionary<HotkeyAction, HotkeyProblem> _problems = new();
    private bool _disposed;

    public HotkeyService()
    {
        _listener = new HwndSource(new HwndSourceParameters("LyricOverlay.Hotkeys") { Width = 0, Height = 0, WindowStyle = 0 });
        _listener.AddHook(Hook);
    }

    public event EventHandler<HotkeyAction>? Pressed;

    /// <summary>Problems from the last <see cref="Apply"/>; actions that registered fine (or are empty) are absent.</summary>
    public IReadOnlyDictionary<HotkeyAction, HotkeyProblem> Problems => _problems;

    /// <summary>Replaces all registrations with <paramref name="config"/> and returns the problems found.</summary>
    public IReadOnlyDictionary<HotkeyAction, HotkeyProblem> Apply(HotkeyConfig config)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        UnregisterAll();
        var problems = new Dictionary<HotkeyAction, HotkeyProblem>(HotkeyBindings.FindProblems(config));
        foreach (var action in HotkeyBindings.All)
        {
            if (problems.ContainsKey(action)
                || !HotkeyGesture.TryParse(HotkeyBindings.Get(config, action), out var gesture))
            {
                continue;
            }

            if (RegisterHotKey(_listener.Handle, IdBase + (int)action, (uint)gesture.Modifiers | ModNoRepeat, (uint)gesture.VirtualKey))
            {
                _registered.Add(action);
            }
            else
            {
                problems[action] = HotkeyProblem.InUse;
            }
        }

        _problems = problems;
        return problems;
    }

    /// <summary>
    /// While recording a new gesture the hotkeys must not fire (Windows would swallow the keystroke), so the recorder
    /// suspends them; resuming re-registers <paramref name="config"/>.
    /// </summary>
    public void SetSuspended(bool suspended, HotkeyConfig config)
    {
        if (suspended)
        {
            UnregisterAll();
        }
        else
        {
            Apply(config);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAll();
        _listener.RemoveHook(Hook);
        _listener.Dispose();
    }

    private void UnregisterAll()
    {
        foreach (var action in _registered)
        {
            UnregisterHotKey(_listener.Handle, IdBase + (int)action);
        }

        _registered.Clear();
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            var action = (HotkeyAction)(wParam.ToInt32() - IdBase);
            if (_registered.Contains(action))
            {
                handled = true;
                Pressed?.Invoke(this, action);
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>Test hook: dispatch as if Windows had delivered <c>WM_HOTKEY</c> for <paramref name="action"/>.</summary>
    internal void Simulate(HotkeyAction action)
    {
        var handled = false;
        Hook(_listener.Handle, WmHotkey, new IntPtr(IdBase + (int)action), IntPtr.Zero, ref handled);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
