using System.Windows;
using System.Windows.Media;
using LyricOverlay.App.Shell;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Spectrum;
using LyricOverlay.Core.Theming;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// Owns the overlay window for the active layout and drives it: follows display changes,
/// polls the player, starts audio capture only while something visible needs it, and
/// ticks every element once per rendered frame (30 Hz while editing).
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
    private readonly OverlayWindow _window;
    private readonly OverlayClock _frames = new();
    private readonly FrameThrottle _editThrottle = new();
    private readonly DisplayTracker _tracker = new();
    private PlayerPoll? _snapshotPoll;
    private string _artists = "";
    private LyricsDocument? _lyrics;
    private bool _visible = true;
    private bool _editing;
    private bool _rendering;

    public OverlayController(
        AppConfig config,
        PollOrchestrator orchestrator,
        IClock clock,
        SpectrumMonitor spectrum,
        VolumeMonitor volume,
        DisplayMonitor displays,
        RendererRegistry registry,
        Func<(double X, double Y)?> cursor)
    {
        Config = config;
        _orchestrator = orchestrator;
        _clock = clock;
        _spectrum = spectrum;
        _volume = volume;
        _displays = displays;
        _cursor = cursor;
        _window = new OverlayWindow(registry);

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
        var layout = config.ActiveLayout;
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
        var layout = Config.ActiveLayout;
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
        var demand = RenderDemand.For(Config.ActiveLayout, Config.Dynamics, _editing, _visible);
        _spectrum.SetDemand(demand.Spectrum, demand.Features);
        _spectrum.Update();

        var nowMs = _clock.MonotonicMs;
        if (_editing && !_editThrottle.TryAdvance(nowMs))
        {
            return;
        }

        var audio = new AudioSnapshot(_spectrum.Frame, _spectrum.IsActive, _spectrum.Features, _volume.Update());
        var frame = _frames.Next(nowMs / 1000.0, _editing, Snapshot(nowMs), audio, Config.Dynamics);
        _window.Tick(frame, Config.Dynamics);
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
