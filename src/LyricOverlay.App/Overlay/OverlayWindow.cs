using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// A borderless, transparent, topmost window covering one display's work area. Click-through
/// and non-activating outside edit mode. Holds one <see cref="ElementHost"/> per element and
/// reuses hosts across config changes when the element keeps its id and type.
/// </summary>
public sealed class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x20;
    private const long WsExToolWindow = 0x80;
    private const long WsExNoActivate = 0x08000000;

    private readonly RendererRegistry _registry;
    private readonly List<ElementHost> _hosts = new();
    private IntPtr _hwnd;
    private bool _clickThrough = true;
    private bool _interactive;
    private double _scale = 1;
    private RenderStyle? _style;

    public OverlayWindow(RendererRegistry registry)
    {
        _registry = registry;
        Title = "LyricOverlay";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Content = new Grid { Children = { Canvas, Adorners } };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExStyle();
        };
    }

    /// <summary>The element canvas. <see cref="Apply"/> owns its children; do not add to it.</summary>
    public Canvas Canvas { get; } = new() { Background = Brushes.Transparent, ClipToBounds = true };

    /// <summary>Top layer for editor chrome (selection frames, grips, guides). Never touched by <see cref="Apply"/>.</summary>
    public Canvas Adorners { get; } = new() { Background = Brushes.Transparent, ClipToBounds = true };

    public IReadOnlyList<ElementHost> Hosts => _hosts;

    public DisplayInfo? Display { get; private set; }

    /// <summary>Design units → DIPs for the current display and layout.</summary>
    public double Scale => _scale;

    /// <summary>Whether mouse input passes through to the windows below (off while editing).</summary>
    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            if (_clickThrough != value)
            {
                _clickThrough = value;
                ApplyExStyle();
            }
        }
    }

    /// <summary>
    /// While click-through, temporarily accept mouse input (an interactive element is under the cursor).
    /// Only WS_EX_TRANSPARENT is dropped; WS_EX_NOACTIVATE stays so a click never steals focus (ADR 0006).
    /// </summary>
    public bool Interactive
    {
        get => _interactive;
        set
        {
            if (_interactive != value)
            {
                _interactive = value;
                ApplyExStyle();
            }
        }
    }

    /// <summary>Moves the window onto <paramref name="display"/>'s work area.</summary>
    public void Place(DisplayInfo display)
    {
        Display = display;
        var area = display.WorkArea;
        Left = area.Left;
        Top = area.Top;
        Width = area.Width;
        Height = area.Height;
        Canvas.Width = area.Width;
        Canvas.Height = area.Height;
    }

    /// <summary>Synchronizes hosts with the layout's elements and re-applies style and scale.</summary>
    public void Apply(LayoutScheme layout, RenderStyle style)
    {
        var area = Display?.WorkArea ?? new LayoutRect(0, 0, Width, Height);
        _scale = LayoutScale.For(area.Height, layout.DesignHeight);
        _style = style;

        var keep = new List<ElementHost>(layout.Elements.Count);
        for (var i = 0; i < layout.Elements.Count; i++)
        {
            var element = layout.Elements[i];
            var host = _hosts.Find(h => h.Element.Id == element.Id && h.Element.Type == element.Type && !keep.Contains(h));
            if (host is null)
            {
                var renderer = _registry.Create(element.Type);
                if (renderer is null)
                {
                    continue;
                }

                host = new ElementHost(element, renderer);
            }

            host.Apply(element, style, _scale, area.Width, area.Height);
            keep.Add(host);
        }

        foreach (var stale in _hosts.Where(h => !keep.Contains(h)))
        {
            Canvas.Children.Remove(stale.View);
        }

        // Z-order follows element order: later elements draw on top.
        _hosts.Clear();
        _hosts.AddRange(keep);
        for (var i = 0; i < _hosts.Count; i++)
        {
            var view = _hosts[i].View;
            var at = Canvas.Children.IndexOf(view);
            if (at != i)
            {
                if (at >= 0)
                {
                    Canvas.Children.RemoveAt(at);
                }

                Canvas.Children.Insert(Math.Min(i, Canvas.Children.Count), view);
            }
        }
    }

    /// <summary>
    /// Re-places every host from its element's current frame offsets, without re-applying style or content.
    /// The cheap path for a move drag, where only offsets change.
    /// </summary>
    public void Relocate()
    {
        foreach (var host in _hosts)
        {
            host.Reposition();
        }
    }

    /// <summary>
    /// Re-applies one element with the style of the last <see cref="Apply"/> (a resize drag changes only its
    /// frame). Returns false when there is nothing to reuse and the caller must apply the whole layout.
    /// </summary>
    public bool Reapply(string id)
    {
        var host = _hosts.Find(h => h.Element.Id == id);
        if (host is null || _style is null)
        {
            return false;
        }

        var area = Display?.WorkArea ?? new LayoutRect(0, 0, Width, Height);
        host.Apply(host.Element, _style, _scale, area.Width, area.Height);
        return true;
    }

    public void Tick(FrameContext frame, DynamicsConfig dynamics)
    {
        foreach (var host in _hosts)
        {
            var intensity = Dynamics.Engaged(host.Element.Dynamics, dynamics) && !frame.Editing
                ? Dynamics.Intensity(host.Element.Dynamics, dynamics)
                : 0;
            host.Tick(frame, intensity);
        }
    }

    /// <summary>Re-asserts topmost (another topmost window may have covered the overlay).</summary>
    public void BringToTop()
    {
        Topmost = false;
        Topmost = true;
    }

    private void ApplyExStyle()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var current = GetWindowLongPtr(_hwnd, GwlExStyle).ToInt64();
        var target = current | WsExToolWindow;
        if (!_clickThrough)
        {
            target &= ~(WsExTransparent | WsExNoActivate);
        }
        else if (_interactive)
        {
            target = (target & ~WsExTransparent) | WsExNoActivate;
        }
        else
        {
            target |= WsExTransparent | WsExNoActivate;
        }
        if (target != current)
        {
            SetWindowLongPtr(_hwnd, GwlExStyle, new IntPtr(target));
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}
