using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Imaging;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Spectrum;
using LyricOverlay.Core.Startup;
using LyricOverlay.Core.Volume;
using LyricOverlay.Core.YesPlayMusic;
using LyricOverlay.Core.YesPlayMusic.Mcp;

namespace LyricOverlay.App;

/// <summary>
/// Full-screen transparent overlay window. Normal mode: fully click-through, non-activating,
/// tool window. Edit mode (tray toggle / Esc): interactive, elements draggable, and a
/// separate resizable editor window (see <see cref="EditorWindow"/>) hosts the property
/// panel, so nothing on the overlay canvas is permanently covered.
/// </summary>
public partial class MainWindow : Window
{
    private const long WsExTransparent = 0x00000020;
    private const long WsExNoActivate = 0x08000000;
    private const long WsExToolWindow = 0x00000080;
    private const int GwlExStyle = -20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    /// <summary>Minimum spacing between edit-mode content previews, ~30 Hz.</summary>
    private const int EditContentFrameIntervalMs = 33;

    private readonly AppConfig _config;
    private readonly ConfigStore _configStore;
    private readonly PollOrchestrator _orchestrator;
    private readonly CoverImageCache _coverCache;
    private readonly AutoStartManager _autoStartManager;
    private readonly string _autoStartValueName;
    private readonly IClock _clock;

    private readonly List<OverlayVisual> _visuals = new();
    private readonly List<TitleArtistVisual> _titleArtistVisuals = new();
    private readonly List<VerticalLyricsVisual> _lyricsVisuals = new();
    private readonly List<KaraokeLineVisual> _karaokeVisuals = new();
    private readonly List<CoverVisual> _coverVisuals = new();
    private readonly List<ProgressVisual> _progressVisuals = new();
    private readonly List<VolumeVisual> _volumeVisuals = new();
    private readonly List<SpectrumVisual> _spectrumVisuals = new();
    private readonly VolumeMonitor _volumeMonitor;
    private readonly SpectrumMonitor _spectrumMonitor;
    private TimeSpan _lastDynamicsRenderingTime = TimeSpan.MinValue;
    private long _lastEditContentAdvanceMs;

    private EditorWindow? _editor;
    private readonly YesPlayMusicMcpClient _mcpClient;
    private IntPtr _hwnd;
    private bool _editMode;
    private OverlayVisual? _selected;
    private LyricsDocument? _currentLyricsDocument;
    private ScreenInfo[] _screens = Array.Empty<ScreenInfo>();
    private Rect _currentBounds;
    private string _currentDeviceName = "";

    public event EventHandler<string>? BalloonRequested;

    /// <summary>Raised whenever edit mode is entered or exited (tray toggle or Esc).</summary>
    public event EventHandler<bool>? EditModeChanged;

    public MainWindow(
        AppConfig config,
        ConfigStore configStore,
        IPlayerPollSource source,
        ProgressTracker tracker,
        LyricsResolver lyricsResolver,
        IClock clock,
        YesPlayMusicMcpClient mcpClient,
        CoverImageCache coverCache,
        AutoStartManager autoStartManager,
        string autoStartValueName,
        IVolumeProvider volumeProvider,
        ISpectrumSource spectrumSource)
    {
        InitializeComponent();
        _config = config;
        _configStore = configStore;
        _clock = clock;
        _mcpClient = mcpClient;
        _undoStack = new EditUndoStack(clock);
        _coverCache = coverCache;
        _autoStartManager = autoStartManager;
        _autoStartValueName = autoStartValueName;
        _volumeMonitor = new VolumeMonitor(volumeProvider, clock);
        _spectrumMonitor = new SpectrumMonitor(spectrumSource, clock);
        // Demand must react to window visibility even when WPF stops rendering the
        // hidden window — the frame hook alone could never stop the capture then.
        IsVisibleChanged += (_, _) => UpdateSpectrumDemand();
        OverlayCanvas.MouseMove += OverlayCanvas_MouseMove;
        OverlayCanvas.MouseLeftButtonUp += OverlayCanvas_MouseLeftButtonUp;

        _orchestrator = new PollOrchestrator(
            source, tracker, lyricsResolver, clock);
        _orchestrator.BalloonRequested += (_, message) => BalloonRequested?.Invoke(this, message);
        _orchestrator.AvailabilityChanged += (_, _) => RefreshElementVisibility();
        _orchestrator.TrackApplied += OnTrackApplied;
        _orchestrator.LyricsApplied += (_, document) => SetLyricsDocument(document);

        _screens = DisplayEnumerator.GetScreens();
        var primaryIndex = Array.FindIndex(_screens, screen => screen.IsPrimary);
        if (primaryIndex >= 0)
        {
            _currentBounds = _screens[primaryIndex].WorkingArea;
            _currentDeviceName = _screens[primaryIndex].DeviceName;
        }
        else
        {
            _currentBounds = SystemParameters.WorkArea;
            _currentDeviceName = "";
        }

        var saved = _config.TargetDisplayDeviceName;
        var savedIndex = saved.Length > 0
            ? Array.FindIndex(_screens, screen => screen.DeviceName == saved)
            : -1;
        if (savedIndex >= 0)
        {
            _currentBounds = _screens[savedIndex].WorkingArea;
            _currentDeviceName = _screens[savedIndex].DeviceName;
        }
        else if (saved.Length > 0)
        {
            _config.TargetDisplayDeviceName = "";
            SaveConfig();
        }

        var oldCanvasWidth = _config.CanvasWidth;
        var oldCanvasHeight = _config.CanvasHeight;
        _config.CanvasWidth = _currentBounds.Width;
        _config.CanvasHeight = _currentBounds.Height;
        if (MigrateElementsForCanvasChange(oldCanvasWidth, oldCanvasHeight))
        {
            SaveConfig();
        }

        Left = _currentBounds.X;
        Top = _currentBounds.Y;
        Width = _currentBounds.Width;
        Height = _currentBounds.Height;

        SeedDefaultElementsIfMissing(_currentBounds);
        BuildElementVisuals();
    }

    // ------------------------------------------------------------------
    // Internal API shared with the editor window
    // ------------------------------------------------------------------

    internal AppConfig Config => _config;

    internal YesPlayMusicMcpClient McpClient => _mcpClient;

    internal List<OverlayVisual> Visuals => _visuals;

    internal OverlayVisual? Selected => _selected;

    internal IReadOnlyList<OverlayVisual> MultiSelection => _multiSelection;

    internal Rect CurrentBounds => _currentBounds;

    internal string CurrentDeviceName => _currentDeviceName;

    internal ScreenInfo[] Screens => _screens;

    /// <summary>Preset order shared between the editor's preset combo and the canvas context menu.</summary>
    internal static readonly (string Label, PresetPosition Preset)[] PresetLabels =
    {
        ("左上", PresetPosition.TopLeft),
        ("顶部居中", PresetPosition.TopCenter),
        ("右上", PresetPosition.TopRight),
        ("左中", PresetPosition.MiddleLeft),
        ("居中", PresetPosition.Center),
        ("右中", PresetPosition.MiddleRight),
        ("左下", PresetPosition.BottomLeft),
        ("底部居中", PresetPosition.BottomCenter),
        ("右下", PresetPosition.BottomRight),
    };

    /// <summary>Re-places the factory element set; used by the editor's reset command.</summary>
    internal void ReSeedDefaultElements()
    {
        _config.Seeded = false;
        SeedDefaultElementsIfMissing(_currentBounds);
    }

    /// <summary>Applies manual LRC text to the current track; returns the status message for the editor.</summary>
    internal string ApplyManualLyricsText(string text) => _orchestrator.ApplyManualLyrics(text);

    /// <summary>Creates the visual for a config already added to the list, wires it up and seeds current track state.</summary>
    internal OverlayVisual? CreateAndRegisterVisual(ElementConfig element)
    {
        var visual = CreateVisual(element);
        if (visual is null)
        {
            return null;
        }

        RegisterVisual(visual);
        SeedVisualFromCurrentTrack(visual);
        return visual;
    }

    /// <summary>
    /// Feeds a freshly added visual the current track state (title, cover, lyrics document)
    /// so it shows content immediately instead of waiting for the next track change.
    /// </summary>
    private void SeedVisualFromCurrentTrack(OverlayVisual visual)
    {
        var poll = _orchestrator.CurrentPoll;
        if (visual is TitleArtistVisual titleArtist)
        {
            titleArtist.TitleText.Text = poll?.Title ?? "";
            titleArtist.ArtistText.Text = poll is null ? "" : string.Join(" / ", poll.Artists);
        }
        else if (visual is VerticalLyricsVisual lyrics)
        {
            lyrics.SetDocument(_currentLyricsDocument);
        }
        else if (visual is KaraokeLineVisual karaoke)
        {
            karaoke.SetDocument(_currentLyricsDocument);
        }
        else if (visual is CoverVisual cover)
        {
            cover.SetCoverUrl(poll?.PicUrl);
        }
    }

    public void WakeUp()
    {
        Topmost = false;
        Topmost = true;
    }

    private DispatcherTimer? _saveTimer;

    /// <summary>Schedules a debounced config write, so a burst of slider ticks or drag frames hits the disk once.</summary>
    public void SaveConfig()
    {
        if (_saveTimer is null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _saveTimer.Tick += (_, _) => SaveConfigNow();
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Writes the config to disk immediately and cancels any pending debounced write.</summary>
    public void SaveConfigNow()
    {
        _saveTimer?.Stop();
        _configStore.Save(_config);
    }

    public void DisposePolling() => _orchestrator.StopPolling();

    public void SetEditMode(bool enabled)
    {
        if (_editMode == enabled)
        {
            return;
        }

        _editMode = enabled;
        EditModeChanged?.Invoke(this, enabled);
        UpdateSpectrumDemand();
        if (enabled)
        {
            RefreshDisplays();
            _editModeEnteredMs = _clock.MonotonicMs;
            _editor ??= new EditorWindow(this);
            _editor.SetEditModeState(true);
            _editor.Show();
        }

        foreach (var visual in _visuals)
        {
            visual.SetEditMode(enabled);
        }

        ApplyEditModeChrome(enabled);
        if (enabled)
        {
            ApplyLyricsDocuments();
            ApplyEditModeSamples();
            if (_selected is not null)
            {
                Select(_selected);
            }
            else
            {
                _editor.NotifySelectionChanged();
            }
        }
        else
        {
            _editor?.SaveBoundsToConfig();
            SaveConfig();
            _editor?.Hide();
            Select(null);
            RestoreLiveContent();
        }

        ApplyWindowExStyles();
        if (enabled)
        {
            Activate();
        }
    }

    /// <summary>The editor window was closed by the user; leave edit mode without touching it again.</summary>
    internal void NotifyEditorClosed()
    {
        _editor = null;
        if (_editMode)
        {
            SetEditMode(false);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyWindowExStyles();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        CompositionTarget.Rendering += OnFrameRendering;
        StartPolling();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= OnFrameRendering;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _orchestrator.StopPolling();
        _spectrumMonitor.SetDemand(false);
        SaveConfigNow();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _editMode)
        {
            SetEditMode(false);
            e.Handled = true;
            return;
        }

        if (_editMode)
        {
            OnEditModeKey(e);
        }
    }

    private void SeedDefaultElementsIfMissing(Rect workArea)
    {
        if (_config.Seeded)
        {
            return;
        }

        foreach (var type in ElementTypeRegistry.All)
        {
            if (_config.Elements.Any(element => element.Kind == type))
            {
                continue;
            }

            var element = ElementFactory.CreateElement(type, _config.Elements.Select(existing => existing.Id), workArea.Width, workArea.Height);
            if (element is not null)
            {
                _config.Elements.Add(element);
            }
        }

        _config.Seeded = true;
        SaveConfig();
    }

    private void BuildElementVisuals()
    {
        foreach (var element in _config.Elements)
        {
            var visual = CreateVisual(element);
            if (visual is null)
            {
                continue;
            }

            RegisterVisual(visual);
        }
    }

    private void RegisterVisual(OverlayVisual visual)
    {
        _visuals.Add(visual);
        visual.SnapTargetProvider = () => _visuals;
        visual.DragPeersProvider = () => _multiSelection;
        visual.EditGestureStarted += OnVisualGestureStarted;
        visual.EditGestureEnded += OnVisualGestureEnded;
        visual.Root.PreviewMouseLeftButtonDown += Visual_PreviewMouseLeftButtonDown;
        visual.Root.ContextMenu = BuildElementContextMenu(visual);
        visual.AttachDynamics(_spectrumMonitor, () => _config.Dynamics);
        ApplyZOrder();
        if (visual is TitleArtistVisual titleArtist)
        {
            _titleArtistVisuals.Add(titleArtist);
        }
        else if (visual is VerticalLyricsVisual lyrics)
        {
            _lyricsVisuals.Add(lyrics);
            lyrics.GlobalShowTranslation = _config.ShowTranslation;
        }
        else if (visual is KaraokeLineVisual karaoke)
        {
            _karaokeVisuals.Add(karaoke);
            karaoke.GlobalShowTranslation = _config.ShowTranslation;
        }
        else if (visual is CoverVisual cover)
        {
            _coverVisuals.Add(cover);
        }
        else if (visual is ProgressVisual progress)
        {
            _progressVisuals.Add(progress);
        }
        else if (visual is VolumeVisual volume)
        {
            _volumeVisuals.Add(volume);
        }
        else if (visual is SpectrumVisual spectrum)
        {
            _spectrumVisuals.Add(spectrum);
        }

        OverlayCanvas.Children.Add(visual.Root);
        visual.GlobalShowShadow = _config.ShowElementShadow;
        ApplyGlobalOutline(visual);
        visual.ApplyConfig();
    }

    private void UnregisterVisual(OverlayVisual visual)
    {
        if (visual is TitleArtistVisual titleArtist)
        {
            _titleArtistVisuals.Remove(titleArtist);
        }
        else if (visual is VerticalLyricsVisual lyrics)
        {
            _lyricsVisuals.Remove(lyrics);
        }
        else if (visual is KaraokeLineVisual karaoke)
        {
            _karaokeVisuals.Remove(karaoke);
        }
        else if (visual is CoverVisual cover)
        {
            _coverVisuals.Remove(cover);
        }
        else if (visual is ProgressVisual progress)
        {
            _progressVisuals.Remove(progress);
        }
        else if (visual is VolumeVisual volume)
        {
            _volumeVisuals.Remove(volume);
        }
        else if (visual is SpectrumVisual spectrum)
        {
            _spectrumVisuals.Remove(spectrum);
        }

        OverlayCanvas.Children.Remove(visual.Root);
    }

    private OverlayVisual? CreateVisual(ElementConfig element) => element switch
    {
        TitleArtistConfig title => new TitleArtistVisual(title, OverlayCanvas, SaveConfig),
        VerticalLyricsConfig lyrics => new VerticalLyricsVisual(lyrics, OverlayCanvas, SaveConfig),
        KaraokeLineConfig karaoke => new KaraokeLineVisual(karaoke, OverlayCanvas, SaveConfig),
        CoverConfig cover => new CoverVisual(cover, OverlayCanvas, SaveConfig, _coverCache),
        ProgressConfig progress => new ProgressVisual(progress, OverlayCanvas, SaveConfig),
        VolumeConfig volume => new VolumeVisual(volume, OverlayCanvas, SaveConfig, _volumeMonitor),
        SpectrumConfig spectrum => new SpectrumVisual(spectrum, OverlayCanvas, SaveConfig, _spectrumMonitor),
        _ => null,
    };

    private void OnFrameRendering(object? sender, EventArgs e)
    {
        // Demand first: starts the shared capture when a visible spectrum element or any
        // dynamics subscriber needs it (never in edit mode), stops it when the last goes.
        UpdateSpectrumDemand();
        _spectrumMonitor.Update();
        var renderingTime = e is RenderingEventArgs rendering ? rendering.RenderingTime : TimeSpan.Zero;

        // Dynamics before the per-type hooks: they read the presentation state it sets
        // (e.g. the karaoke fill brightness).
        var dynamicsDt = DynamicsDeltaSeconds(renderingTime);
        foreach (var visual in _visuals)
        {
            visual.UpdateDynamics(dynamicsDt);
        }

        foreach (var visual in _spectrumVisuals)
        {
            visual.UpdateFrame(renderingTime);
        }

        foreach (var visual in _volumeVisuals)
        {
            visual.UpdateFrame();
        }

        var poll = _orchestrator.CurrentPoll;
        if (poll?.TrackId is null)
        {
            if (_editMode && TryAdvanceEditContent())
            {
                // No live track: sweep the built-in sample through lyrics, karaoke and
                // progress elements so they render something positionable in edit mode.
                var samplePosition = SamplePosition();
                foreach (var visual in _lyricsVisuals)
                {
                    visual.UpdateFrame(samplePosition);
                }

                foreach (var visual in _karaokeVisuals)
                {
                    visual.UpdateFrame(samplePosition);
                }

                foreach (var visual in _progressVisuals)
                {
                    visual.UpdateFrame(samplePosition, SampleContent.DurationSeconds);
                }
            }

            UpdateSizeLabel();
            return;
        }

        if (!_editMode || TryAdvanceEditContent())
        {
            var position = _orchestrator.PositionSecondsAtMonotonic(_clock.MonotonicMs);
            var duration = _orchestrator.CurrentDurationSeconds;
            foreach (var visual in _lyricsVisuals)
            {
                visual.UpdateFrame(position);
            }

            foreach (var visual in _karaokeVisuals)
            {
                visual.UpdateFrame(position);
            }

            foreach (var visual in _progressVisuals)
            {
                visual.UpdateFrame(position, duration);
            }
        }

        UpdateSizeLabel();
    }

    /// <summary>
    /// Advances and gates the edit-mode content preview (sample sweep, or live-track
    /// lyrics/karaoke/progress updates): returns whether it should run on this frame, at
    /// most once per <see cref="EditContentFrameIntervalMs"/>. Edit mode is a layout
    /// workspace, and every content frame re-composites the whole transparent layered
    /// window in software — at vsync (worse on 120/144 Hz monitors) that alone overwhelms
    /// the render thread. 30 Hz is plenty for a preview; normal mode is untouched.
    /// </summary>
    private bool TryAdvanceEditContent()
    {
        var now = _clock.MonotonicMs;
        if (now - _lastEditContentAdvanceMs < EditContentFrameIntervalMs)
        {
            return false;
        }

        _lastEditContentAdvanceMs = now;
        return true;
    }

    /// <summary>
    /// The shared audio capture runs only while the overlay shows at least one visible
    /// spectrum element or one dynamics subscriber outside edit mode (power first): with
    /// no demand the shared source stops and its device is released.
    /// </summary>
    private void UpdateSpectrumDemand()
    {
        var live = !_editMode && IsVisible;
        var spectrumDemand = live && _spectrumVisuals.Any(visual => visual.Config.Visible);
        var featuresDemand = live && _config.Dynamics.Enabled && _visuals.Any(visual => visual.WantsDynamics);
        _spectrumMonitor.SetDemand(spectrumDemand, featuresDemand);
    }

    /// <summary>Seconds since the previous dynamics-advanced frame, clamped like the spectrum fps throttle.</summary>
    private double DynamicsDeltaSeconds(TimeSpan renderingTime)
    {
        if (_lastDynamicsRenderingTime == TimeSpan.MinValue)
        {
            _lastDynamicsRenderingTime = renderingTime;
            return 1.0 / 60;
        }

        var elapsed = (renderingTime - _lastDynamicsRenderingTime).TotalSeconds;
        _lastDynamicsRenderingTime = renderingTime;
        return Math.Clamp(elapsed, 0, 0.5);
    }

    private async void StartPolling()
    {
        _orchestrator.StartPolling();
        var ct = _orchestrator.PollingToken;
        try
        {
            while (true)
            {
                await _orchestrator.PollLoopTickAsync(ct);
                await Task.Delay(PollInterval, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnTrackApplied(object? sender, PlayerPoll? poll)
    {
        _editor?.SetCurrentTrack(poll);

        if (_editMode)
        {
            // Edit mode keeps displayed content stable (samples or the pre-edit track);
            // the next poll after leaving edit mode re-syncs everything.
            return;
        }

        var hasTrack = poll?.TrackId is not null;
        var displayText = hasTrack ? poll!.Title : "";
        var artistText = hasTrack ? string.Join(" / ", poll!.Artists) : "";
        foreach (var visual in _titleArtistVisuals)
        {
            visual.TitleText.Text = displayText;
            visual.ArtistText.Text = artistText;
        }

        foreach (var visual in _coverVisuals)
        {
            visual.SetCoverUrl(poll?.PicUrl);
        }

        SetLyricsDocument(null);
    }

    internal void RefreshElementVisibility()
    {
        var hasTrack = _orchestrator.CurrentPoll?.TrackId is not null;
        foreach (var visual in _visuals)
        {
            visual.RefreshVisibility(_orchestrator.IsAvailable, hasTrack);
        }
    }

    private void ApplyWindowExStyles()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var current = GetWindowLongPtr(_hwnd, GwlExStyle).ToInt64();
        long target;
        if (_editMode)
        {
            target = current | WsExToolWindow;
            target &= ~(WsExTransparent | WsExNoActivate);
        }
        else
        {
            target = current | WsExTransparent | WsExNoActivate | WsExToolWindow;
        }

        if (target != current)
        {
            SetWindowLongPtr(_hwnd, GwlExStyle, new IntPtr(target));
        }
    }

    internal void Select(OverlayVisual? visual) => Select(visual, additive: false);

    /// <summary>
    /// Selects an element (or toggles it in the multi-selection): refreshes the selection
    /// boxes, the editor panel, and the batch toolbar.
    /// </summary>
    internal void Select(OverlayVisual? visual, bool additive)
    {
        if (additive && visual is not null)
        {
            if (_multiSelection.Contains(visual))
            {
                _multiSelection.Remove(visual);
                if (_selected == visual)
                {
                    _selected = _multiSelection.LastOrDefault();
                }
            }
            else
            {
                _multiSelection.Add(visual);
                _selected = visual;
            }
        }
        else
        {
            _multiSelection.Clear();
            if (visual is not null)
            {
                _multiSelection.Add(visual);
            }

            _selected = visual;
        }

        ApplySelectionVisuals();
        _editor?.NotifySelectionChanged();
        UpdateAlignToolbar();
    }

    /// <summary>Pushes the global outline settings (toggle, color, thickness) onto one visual.</summary>
    internal void ApplyGlobalOutline(OverlayVisual visual)
    {
        visual.GlobalShowOutline = _config.ShowElementOutline;
        visual.OutlineColor = OverlayVisual.TryParseColor(_config.ElementOutlineColor, out var color)
            ? color
            : Colors.Black;
        visual.OutlineThickness = _config.ElementOutlineThickness;
    }

    /// <summary>Raised whenever the auto-start setting changes (settings page or tray).</summary>
    public event EventHandler<bool>? AutoStartChanged;

    /// <summary>
    /// Applies the auto-start setting: writes or removes the registry Run entry and
    /// persists. Idempotent — a same-value call is a no-op.
    /// </summary>
    public void SetAutoStart(bool enabled)
    {
        if (_config.AutoStart == enabled)
        {
            return;
        }

        _config.AutoStart = enabled;
        _autoStartManager.Apply(_autoStartValueName, enabled);
        SaveConfig();
        AutoStartChanged?.Invoke(this, enabled);
    }

    /// <summary>
    /// Moves the window and element coordinates to the given screen. Positions scale
    /// proportionally from the current bounds and clamp so nothing flies off-screen.
    /// All geometry is in WPF DIPs (see <see cref="DisplayEnumerator"/>).
    /// </summary>
    internal void ApplyDisplay(ScreenInfo screen)
    {
        var newBounds = screen.WorkingArea;
        if (screen.DeviceName == _currentDeviceName && newBounds == _currentBounds)
        {
            return;
        }

        var oldBounds = _currentBounds;
        DisplayLayout.MigrateElements(
            _config.Elements,
            oldBounds.Width, oldBounds.Height,
            newBounds.Width, newBounds.Height);

        foreach (var visual in _visuals)
        {
            visual.ApplyConfig();
        }

        Left = newBounds.X;
        Top = newBounds.Y;
        Width = newBounds.Width;
        Height = newBounds.Height;
        _currentBounds = newBounds;
        _currentDeviceName = screen.DeviceName;
        _config.CanvasWidth = newBounds.Width;
        _config.CanvasHeight = newBounds.Height;
        SaveConfig();
    }

    /// <summary>
    /// Re-reads the display topology after a change: follows the target display when its
    /// bounds moved and falls back to the primary display (clearing the saved target)
    /// when the target no longer exists — so the overlay never stays off-screen after
    /// monitors are plugged or unplugged. The editor's display combo, when open, follows.
    /// </summary>
    private void RefreshDisplays()
    {
        var saved = _config.TargetDisplayDeviceName;
        _screens = DisplayEnumerator.GetScreens();
        if (saved.Length > 0 && !_screens.Any(screen => screen.DeviceName == saved))
        {
            _config.TargetDisplayDeviceName = "";
        }

        if (_screens.Length > 0)
        {
            var index = Array.FindIndex(_screens, screen => screen.DeviceName == _config.TargetDisplayDeviceName);
            if (index < 0)
            {
                index = Array.FindIndex(_screens, screen => screen.IsPrimary);
            }

            if (index < 0)
            {
                index = 0;
            }

            ApplyDisplay(_screens[index]);
        }

        _editor?.PopulateDisplayCombo();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(RefreshDisplays);
    }

    /// <summary>
    /// Migrates element positions when the overlay canvas size differs from the size the
    /// positions were laid out for (see <see cref="AppConfig.CanvasWidth"/>). Returns
    /// whether anything was migrated.
    /// </summary>
    private bool MigrateElementsForCanvasChange(double oldWidth, double oldHeight)
    {
        if (oldWidth <= 0 || oldHeight <= 0)
        {
            return false;
        }

        if (Math.Abs(oldWidth - _currentBounds.Width) < 0.5
            && Math.Abs(oldHeight - _currentBounds.Height) < 0.5)
        {
            return false;
        }

        DisplayLayout.MigrateElements(
            _config.Elements,
            oldWidth, oldHeight,
            _currentBounds.Width, _currentBounds.Height);
        return true;
    }

    private void SetLyricsDocument(LyricsDocument? document)
    {
        _currentLyricsDocument = document;
        ApplyLyricsDocuments();
    }

    /// <summary>
    /// Pushes the current document (or, in edit mode without one, the built-in sample
    /// lyrics) into every lyrics element and refreshes visibility rules.
    /// </summary>
    private void ApplyLyricsDocuments()
    {
        var document = _currentLyricsDocument ?? (_editMode ? SampleLyrics() : null);
        foreach (var visual in _lyricsVisuals)
        {
            visual.SetDocument(document);
        }

        foreach (var visual in _karaokeVisuals)
        {
            visual.SetDocument(document);
        }

        RefreshElementVisibility();
    }

    private LyricsDocument? _sampleLyrics;

    /// <summary>Lazy-built sample document shared by all lyrics elements during edit mode.</summary>
    private LyricsDocument SampleLyrics() => _sampleLyrics ??= SampleContent.Lyrics();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}
