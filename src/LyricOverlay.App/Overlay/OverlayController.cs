using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.App.Platform;
using LyricOverlay.App.Shell;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Interaction;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Spectrum;
using LyricOverlay.Core.Theming;
using LyricOverlay.Core.Visibility;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// Owns the overlay window for the active layout and drives it: follows display changes,
/// polls the player, starts audio capture only while something visible needs it, and
/// ticks every element once per rendered frame (30 Hz while editing). Outside edit mode the
/// 智能显隐 rules (<see cref="VisibilityEngine"/>) are evaluated every frame and faded in over
/// <see cref="VisibilityFader.FadeSeconds"/>; a rule's layout switch is temporary and never saved.
/// </summary>
internal sealed class OverlayController : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly PollOrchestrator _orchestrator;
    private readonly IClock _clock;
    private readonly SpectrumMonitor _spectrum;
    private readonly VolumeMonitor _volume;
    private readonly DisplayMonitor _displays;
    private readonly Func<(double X, double Y)?> _cursor;
    private readonly Func<(string? Process, bool Fullscreen)> _foreground;
    private readonly VisibilityFader _fader = new();
    private readonly PauseTimer _pause = new();
    private readonly OverlayWindow _window;
    private readonly OverlayClock _frames = new();
    private readonly FrameThrottle _editThrottle = new();
    private readonly DisplayTracker _tracker = new();
    private PlayerPoll? _snapshotPoll;
    private string _artists = "";
    private LyricsDocument? _lyrics;
    private bool _visible = true;
    private bool _editing;
    private bool _dimmed;
    private bool _rendering;
    private string? _layoutOverride;
    private long? _lastFrameMs;
    private readonly IVolumeController? _volumeController;
    private readonly Core.Media.IMediaSession? _media;
    private readonly Core.SystemStatus.SystemMetricsMonitor? _metrics;
    private int _hitIndex = -1;
    private bool _pressed;

    public OverlayController(
        AppConfig config,
        PollOrchestrator orchestrator,
        IClock clock,
        SpectrumMonitor spectrum,
        VolumeMonitor volume,
        DisplayMonitor displays,
        RendererRegistry registry,
        Func<(double X, double Y)?> cursor,
        Func<(string? Process, bool Fullscreen)>? foreground = null,
        IVolumeController? volumeController = null,
        Core.Media.IMediaSession? media = null,
        Core.SystemStatus.SystemMetricsMonitor? metrics = null)
    {
        _volumeController = volumeController;
        _media = media;
        _metrics = metrics;
        Config = config;
        _orchestrator = orchestrator;
        _clock = clock;
        _spectrum = spectrum;
        _volume = volume;
        _displays = displays;
        _cursor = cursor;
        _foreground = foreground ?? (() => (null, false));
        _window = new OverlayWindow(registry);
        // Window-level preview: the Adorners layer (transparent, hit-testable) sits above Canvas as a
        // sibling, so Canvas-level handlers never see the input. Handlers bail out while editing.
        _window.PreviewMouseWheel += OnMouseWheel;
        _window.PreviewMouseLeftButtonDown += OnMouseDown;
        _window.PreviewMouseLeftButtonUp += OnMouseUp;

        _orchestrator.BalloonRequested += (_, message) => BalloonRequested?.Invoke(this, message);
        _orchestrator.TrackApplied += (_, _) => _lyrics = null;
        _orchestrator.LyricsApplied += (_, document) => _lyrics = document;
        _displays.Changed += (_, list) => PlaceOnDisplay(list);
    }

    public event EventHandler<string>? BalloonRequested;

    public AppConfig Config { get; private set; }

    public OverlayWindow Window => _window;

    public bool Visible => _visible;

    public bool Editing => _editing;

    /// <summary>The 临时穿透变淡 state toggled by hotkey: the overlay drops to <c>Visibility.HoverOpacity</c> (never while editing).</summary>
    public bool Dimmed => _dimmed;

    /// <summary>Layout a 智能显隐 rule switched to (shown instead of the active one), or null.</summary>
    public string? LayoutOverride => _layoutOverride;

    /// <summary>The layout on screen: the rule override when it still exists, else the active layout.</summary>
    public LayoutScheme? DisplayedLayout
        => _layoutOverride is { } id && Config.Layouts.FirstOrDefault(l => l.Id == id) is { } layout
            ? layout
            : Config.ActiveLayout;

    public void SetDimmed(bool dimmed)
    {
        _dimmed = dimmed;
        ApplyDim();
    }

    private void ApplyDim()
    {
        var dim = _dimmed && !_editing ? Math.Clamp(Config.Visibility.HoverOpacity, 0.05, 1) : 1;
        var opacity = dim * (_editing ? 1 : _fader.Global);
        if (Math.Abs(_window.Opacity - opacity) > 0.001 || (opacity is 0 or 1 && _window.Opacity != opacity))
        {
            _window.Opacity = opacity;
        }
    }

    public void Start()
    {
        PlaceOnDisplay(_displays.Current);
        ApplyConfig(Config);
        _window.Show();
        _displays.Attach(_window);
        StartRendering();
        StartPolling();
    }

    /// <summary>Re-applies the whole config (layout, theme, element props).</summary>
    public void ApplyConfig(AppConfig config)
    {
        Config = config;
        var layout = DisplayedLayout;
        if (layout is null)
        {
            return;
        }

        if (_tracker.Update(_displays.Current, layout.Display, _cursor()) && _tracker.Current is { } display)
        {
            _window.Place(display);
        }

        var style = new RenderStyle(ThemeCatalog.Resolve(config, layout), config.General);
        _window.Apply(layout, style);
    }

    public void SwitchLayout(string id)
    {
        if (Config.Layouts.Any(l => l.Id == id) && Config.ActiveLayoutId != id)
        {
            Config.ActiveLayoutId = id;
            ApplyConfig(Config);
        }
    }

    public void SetVisible(bool visible)
    {
        if (_visible == visible)
        {
            return;
        }

        _visible = visible;
        if (visible)
        {
            _window.Show();
            _window.BringToTop();
            StartRendering();
        }
        else
        {
            _window.Hide();
            SetInteractive(-1);
            StopRendering();
        }
    }

    public void SetEditing(bool editing)
    {
        if (_editing == editing)
        {
            return;
        }

        _editing = editing;
        _window.ClickThrough = !editing;
        SetInteractive(-1);

        // Rules pause while editing: show the real active layout, fully opaque.
        _fader.Reset();
        _lastFrameMs = null;
        foreach (var host in _window.Hosts)
        {
            host.SmartOpacity = 1;
        }

        SetLayoutOverride(null);
        ApplyDim();
        _editThrottle.Reset();
        if (editing && !_visible)
        {
            SetVisible(true);
        }
    }

    public void BringToTop()
    {
        SetVisible(true);
        _window.BringToTop();
    }

    public void Dispose()
    {
        StopRendering();
        _spectrum.SetDemand(false);
        _spectrum.Update();
        _orchestrator.StopPolling();
        _window.Close();
    }

    private void PlaceOnDisplay(IReadOnlyList<DisplayInfo> displays)
    {
        var layout = DisplayedLayout;
        if (layout is null)
        {
            return;
        }

        // Follow-cursor only picks at startup; afterwards the tracker keeps the chosen device.
        if (_tracker.Update(displays, layout.Display, _cursor()) && _tracker.Current is { } display)
        {
            _window.Place(display);
            _window.Apply(layout, new RenderStyle(ThemeCatalog.Resolve(Config, layout), Config.General));
        }
    }

    private void StartRendering()
    {
        if (!_rendering)
        {
            _rendering = true;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    private void StopRendering()
    {
        if (_rendering)
        {
            _rendering = false;
            CompositionTarget.Rendering -= OnRendering;
            _spectrum.SetDemand(false);
            _spectrum.Update();
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var nowMs = _clock.MonotonicMs;
        var hidden = !_editing && UpdateVisibility(nowMs);

        var demand = RenderDemand.For(DisplayedLayout, Config.Dynamics, _editing, _visible && !hidden);
        _spectrum.SetDemand(demand.Spectrum, demand.Features);
        _spectrum.Update();

        // 系统指标: sampled off the UI thread only while a visible 系统状态 element needs them.
        Core.SystemStatus.SystemMetrics? metrics = null;
        if (_metrics is not null && demand.Metrics)
        {
            _metrics.IntervalMs = (long)demand.MetricsIntervalMs;
            _metrics.HwinfoEnabled = Config.SystemStatus.HwinfoEnabled;
            metrics = _metrics.Update();
        }

        if (hidden || (_editing && !_editThrottle.TryAdvance(nowMs)))
        {
            return;
        }

        var audio = new AudioSnapshot(_spectrum.Frame, _spectrum.IsActive, _spectrum.Features, _volume.Update());
        var frame = _frames.Next(nowMs / 1000.0, _editing, Snapshot(nowMs), audio, Config.Dynamics, metrics: metrics);
        _window.Tick(frame, Config.Dynamics);
    }

    /// <summary>
    /// Evaluates the 智能显隐 rules and advances the fade. Returns true when the overlay is fully
    /// faded out and settled, so the frame can skip ticking elements.
    /// </summary>
    private bool UpdateVisibility(long nowMs)
    {
        var rules = Config.Visibility;
        var (process, fullscreen) = _foreground();
        var pausedFor = _pause.Sample(_orchestrator.IsPlaying, nowMs);

        var hosts = _window.Hosts;
        var bounds = new LayoutRect[hosts.Count];
        var targets = new LayoutRect[hosts.Count];
        var anyTarget = false;
        for (var i = 0; i < hosts.Count; i++)
        {
            bounds[i] = hosts[i].IsShown ? hosts[i].Bounds : default;
            var interactive = hosts[i].IsShown && InteractionTargets.IsInteractive(hosts[i].Element);
            hosts[i].HitSurface = interactive;
            if (interactive)
            {
                targets[i] = bounds[i];
                anyTarget = true;
            }
        }

        // 交互元素 (ADR 0006): hit-test the cursor; hover dim spares the element that is clickable right now.
        var cursor = CanvasCursor(rules, anyTarget);
        var hit = anyTarget && cursor is { } at ? InteractionHitTester.Hit(targets, at.X, at.Y) : -1;
        var interaction = Config.Interaction;
        var modifierDown = interaction.Mode == ClickMode.Modifier && hit >= 0 && KeyState.IsDown(interaction.Modifier);
        var clickable = InteractionPolicy.Decide(false, false, _dimmed, interaction.Mode, modifierDown, hit >= 0);

        var snapshot = new VisibilitySnapshot(process, fullscreen, _orchestrator.IsPlaying, pausedFor, cursor, bounds, clickable ? hit : -1);
        var decision = VisibilityEngine.Evaluate(rules, snapshot);

        // A hiding rule (fullscreen, process list, paused fade) always passes clicks through;
        // a layout switch rebuilds the hosts, so the hit index is stale until the next frame.
        var before = DisplayedLayout;
        SetLayoutOverride(decision.LayoutId);
        var stillClickable = clickable && decision.GlobalOpacity > 0 && ReferenceEquals(before, DisplayedLayout);
        SetInteractive(stillClickable ? hit : -1, cursor);

        // A layout switch can rebuild the hosts; per-element values then restart next frame.
        if (_window.Hosts.Count != decision.PerElementOpacity.Count)
        {
            decision = decision with { PerElementOpacity = Enumerable.Repeat(1.0, _window.Hosts.Count).ToArray() };
        }

        var delta = _lastFrameMs is { } last ? Math.Clamp((nowMs - last) / 1000.0, 0, 1) : 0;
        _lastFrameMs = nowMs;
        _fader.Step(decision, delta);

        for (var i = 0; i < _window.Hosts.Count; i++)
        {
            _window.Hosts[i].SmartOpacity = _fader.Elements[i];
        }

        ApplyDim();
        return _fader.Global <= 0 && !_fader.Animating;
    }

    /// <summary>
    /// Cursor in canvas DIPs, read only when the hover rule is on or the layout shows an 交互元素
    /// (PRD: no polling otherwise).
    /// </summary>
    private (double X, double Y)? CanvasCursor(VisibilityRules rules, bool interactive)
    {
        if ((!rules.HoverDim && !interactive) || _window.Display is not { } display || _cursor() is not { } cursor)
        {
            return null;
        }

        return (cursor.X - display.WorkArea.Left, cursor.Y - display.WorkArea.Top);
    }

    /// <summary>Applies the clickable element (−1 for none): window hit-testing plus hover/press feedback.</summary>
    private void SetInteractive(int index, (double X, double Y)? cursor = null)
    {
        _hitIndex = index;
        _window.Interactive = index >= 0;
        if (index < 0)
        {
            _pressed = false;
        }

        var hosts = _window.Hosts;
        for (var i = 0; i < hosts.Count; i++)
        {
            if (hosts[i].Renderer is not IInteractiveRenderer renderer)
            {
                continue;
            }

            var hovered = i == index;
            var overAction = hovered && cursor is { } c
                && renderer.HitAction(_window.Canvas.TranslatePoint(new Point(c.X, c.Y), renderer.View));
            renderer.SetPointer(hovered, overAction, overAction && _pressed);
        }
    }

    /// <summary>The volume element under the mouse while it is clickable (never in edit mode), with its host.</summary>
    private (ElementHost Host, VolumeProps Props)? TargetVolume(MouseEventArgs e)
    {
        if (_editing || !_window.Interactive || _volumeController is null || _hitIndex < 0 || _hitIndex >= _window.Hosts.Count)
        {
            return null;
        }

        var host = _window.Hosts[_hitIndex];
        var p = e.GetPosition(_window.Canvas);
        return host.IsShown && host.Element.Props is VolumeProps props && InteractionHitTester.Hit([host.Bounds], p.X, p.Y) == 0
            ? (host, props)
            : null;
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TargetVolume(e) is not { } target)
        {
            return;
        }

        e.Handled = true;
        if (_volume.Current is { } state && VolumeStep.Apply(state.Level, e.Delta, target.Props.WheelStep) is { } level)
        {
            _volumeController!.SetLevel(level);
            _volume.Invalidate();
        }
    }

    /// <summary>The available 媒体按钮 under the mouse while its element is clickable (never in edit mode).</summary>
    private Core.Config.MediaButtonKind? TargetMediaButton(MouseEventArgs e)
    {
        if (_editing || !_window.Interactive || _hitIndex < 0 || _hitIndex >= _window.Hosts.Count)
        {
            return null;
        }

        var host = _window.Hosts[_hitIndex];
        var p = e.GetPosition(_window.Canvas);
        return host.IsShown && host.Renderer is Renderers.MediaControlsRenderer renderer && InteractionHitTester.Hit([host.Bounds], p.X, p.Y) == 0
            ? renderer.ActionAt(e.GetPosition(renderer.View))
            : null;
    }

    private void PressMediaButton(Core.Config.MediaButtonKind kind)
    {
        switch (kind)
        {
            case Core.Config.MediaButtonKind.Previous:
                _ = _media?.PreviousAsync();
                break;
            case Core.Config.MediaButtonKind.PlayPause:
                _ = _media?.PlayPauseAsync();
                break;
            case Core.Config.MediaButtonKind.Next:
                _ = _media?.NextAsync();
                break;
            case Core.Config.MediaButtonKind.Mute:
                if (_volumeController is not null && _volume.Current is { } state)
                {
                    _volumeController.SetMuted(!state.IsMuted);
                    _volume.Invalidate();
                }

                break;
        }
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (TargetMediaButton(e) is { } button)
        {
            e.Handled = true;
            _pressed = true;
            PressMediaButton(button);
            return;
        }

        if (TargetVolume(e) is not { } target
            || !target.Props.ClickIconToMute
            || target.Host.Renderer is not IInteractiveRenderer renderer
            || !renderer.HitAction(e.GetPosition(renderer.View)))
        {
            return;
        }

        e.Handled = true;
        _pressed = true;
        if (_volume.Current is { } state)
        {
            _volumeController!.SetMuted(!state.IsMuted);
            _volume.Invalidate();
        }
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressed)
        {
            _pressed = false;
            e.Handled = !_editing;
        }
    }

    private void SetLayoutOverride(string? layoutId)
    {
        if (string.IsNullOrWhiteSpace(layoutId) || Config.Layouts.All(l => l.Id != layoutId))
        {
            layoutId = null;
        }

        if (_layoutOverride == layoutId)
        {
            return;
        }

        var before = DisplayedLayout;
        _layoutOverride = layoutId;
        if (!ReferenceEquals(before, DisplayedLayout))
        {
            ApplyConfig(Config);
        }
    }

    private TrackSnapshot Snapshot(long nowMs)
    {
        var poll = _orchestrator.CurrentPoll;
        if (poll?.TrackId is null)
        {
            return TrackSnapshot.None;
        }

        if (!ReferenceEquals(poll, _snapshotPoll))
        {
            _snapshotPoll = poll;
            _artists = string.Join(" / ", poll.Artists);
        }

        var position = _orchestrator.PositionSecondsAtMonotonic(nowMs) - Config.Lyrics.OffsetMs / 1000.0;
        return new TrackSnapshot(
            true,
            poll.Title,
            _artists,
            poll.PicUrl,
            Math.Max(0, position),
            _orchestrator.CurrentDurationSeconds,
            _lyrics);
    }

    private void StartPolling()
    {
        _orchestrator.StartPolling();
        _ = PollLoopAsync(_orchestrator.PollingToken);
    }

    private async Task PollLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await _orchestrator.PollLoopTickAsync(token);
                await Task.Delay(PollInterval, token);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
