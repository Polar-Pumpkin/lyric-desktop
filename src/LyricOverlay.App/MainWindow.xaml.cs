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
using LyricOverlay.Core.Startup;
using LyricOverlay.Core.Volume;
using LyricOverlay.Core.YesPlayMusic;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using CheckBox = System.Windows.Controls.CheckBox;

namespace LyricOverlay.App;

/// <summary>
/// Full-screen transparent overlay window. Normal mode: fully click-through, non-activating,
/// tool window. Edit mode (tray toggle / Esc): interactive, elements draggable, side panel edits
/// display properties which persist to the JSON config.
/// </summary>
public partial class MainWindow : Window
{
    private const long WsExTransparent = 0x00000020;
    private const long WsExNoActivate = 0x08000000;
    private const long WsExToolWindow = 0x00000080;
    private const int GwlExStyle = -20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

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
    private readonly VolumeMonitor _volumeMonitor;

    private IntPtr _hwnd;
    private bool _editMode;
    private bool _loadingPanel;
    private bool _loadingSettings;
    private bool _loadingElementList;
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
        PlayerApiClient client,
        ProgressTracker tracker,
        LyricsResolver lyricsResolver,
        IClock clock,
        CoverImageCache coverCache,
        AutoStartManager autoStartManager,
        string autoStartValueName,
        IVolumeProvider volumeProvider)
    {
        InitializeComponent();
        _config = config;
        _configStore = configStore;
        _clock = clock;
        _undoStack = new EditUndoStack(clock);
        _coverCache = coverCache;
        _autoStartManager = autoStartManager;
        _autoStartValueName = autoStartValueName;
        _volumeMonitor = new VolumeMonitor(volumeProvider, clock);
        OverlayCanvas.MouseMove += OverlayCanvas_MouseMove;
        OverlayCanvas.MouseLeftButtonUp += OverlayCanvas_MouseLeftButtonUp;

        _orchestrator = new PollOrchestrator(
            client, tracker, lyricsResolver, clock, PlayerApiScales.DurationToSecondsScale);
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

        PopulateFontCombo(FontFamilyCombo);
        PopulateFontCombo(ChineseFontFamilyCombo);
        NewElementTypeCombo.ItemsSource = ElementTypeRegistry.All.Select(type => type.DisplayLabel()).ToList();
        NewElementTypeCombo.SelectedIndex = 0;
        AttachValueBoxSync();
        WireLayerList();

        SeedDefaultElementsIfMissing(_currentBounds);
        BuildElementVisuals();
        PopulateDisplayCombo();
        _loadingSettings = true;
        GlobalTranslationCheck.IsChecked = _config.ShowTranslation;
        GlobalShadowCheck.IsChecked = _config.ShowElementShadow;
        GlobalOutlineCheck.IsChecked = _config.ShowElementOutline;
        GlobalOutlineColorField.Text = _config.ElementOutlineColor;
        GlobalOutlineThicknessSlider.Value = _config.ElementOutlineThickness;
        AutoStartCheck.IsChecked = _config.AutoStart;
        _loadingSettings = false;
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
        if (enabled)
        {
            RefreshDisplays();
            _editModeEnteredMs = _clock.MonotonicMs;
        }

        foreach (var visual in _visuals)
        {
            visual.SetEditMode(enabled);
        }

        ApplyEditModeChrome(enabled);
        EditPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        RevealPanelButton.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (enabled)
        {
            ApplyLyricsDocuments();
            ApplyEditModeSamples();
            if (_selected is not null)
            {
                Select(_selected);
            }
        }
        else
        {
            Select(null);
            RestoreLiveContent();
        }

        ApplyWindowExStyles();
        if (enabled)
        {
            Activate();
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

        RebuildElementList();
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
        _ => null,
    };

    private void OnFrameRendering(object? sender, EventArgs e)
    {
        foreach (var visual in _volumeVisuals)
        {
            visual.UpdateFrame();
        }

        var poll = _orchestrator.CurrentPoll;
        if (poll?.TrackId is null)
        {
            if (_editMode)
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

        UpdateSizeLabel();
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
        var hasTrack = poll?.TrackId is not null;
        var displayText = hasTrack ? poll!.Title : "";
        var artistText = hasTrack ? string.Join(" / ", poll!.Artists) : "";
        ManualTrackLabel.Text = hasTrack ? $"当前曲目：{poll!.Title}" : "当前曲目：无";

        if (_editMode)
        {
            // Edit mode keeps displayed content stable (samples or the pre-edit track);
            // the next poll after leaving edit mode re-syncs everything.
            return;
        }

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

    private void RefreshElementVisibility()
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

    private void Select(OverlayVisual? visual) => Select(visual, additive: false);

    /// <summary>
    /// Selects an element (or toggles it in the multi-selection): refreshes the selection
    /// boxes, the layer list highlight, the panel, and the batch toolbar.
    /// </summary>
    private void Select(OverlayVisual? visual, bool additive)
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
        SyncListSelection();
        SyncSelectedPanel();
        UpdateAlignToolbar();
    }

    /// <summary>Syncs the selected-element panel header and property editors to the primary selection.</summary>
    private void SyncSelectedPanel()
    {
        if (_selected is null)
        {
            SelectedElementLabel.Text = _multiSelection.Count > 1
                ? $"已选 {_multiSelection.Count} 个元素（面板显示最后点击的元素）"
                : "未选中元素";
            return;
        }

        SelectedElementLabel.Text = _selected.DisplayName;
        SyncPanel(_selected);
    }

    private void DisplayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || DisplayCombo.SelectedIndex < 0)
        {
            return;
        }

        var screen = _screens[DisplayCombo.SelectedIndex];
        if (screen.DeviceName == _config.TargetDisplayDeviceName)
        {
            return;
        }

        _config.TargetDisplayDeviceName = screen.DeviceName;
        ApplyDisplay(screen);
    }

    private void GlobalTranslationCheck_Checked(object sender, RoutedEventArgs e) => CommitGlobalTranslation();

    private void GlobalTranslationCheck_Unchecked(object sender, RoutedEventArgs e) => CommitGlobalTranslation();

    private void CommitGlobalTranslation()
    {
        if (_loadingSettings)
        {
            return;
        }

        PushUndoSnapshot("global-translation");
        _config.ShowTranslation = GlobalTranslationCheck.IsChecked == true;
        foreach (var visual in _lyricsVisuals)
        {
            visual.GlobalShowTranslation = _config.ShowTranslation;
        }

        foreach (var visual in _karaokeVisuals)
        {
            visual.GlobalShowTranslation = _config.ShowTranslation;
        }

        SaveConfig();
    }

    private void GlobalShadowCheck_Checked(object sender, RoutedEventArgs e) => CommitGlobalShadow();

    private void GlobalShadowCheck_Unchecked(object sender, RoutedEventArgs e) => CommitGlobalShadow();

    private void CommitGlobalShadow()
    {
        if (_loadingSettings)
        {
            return;
        }

        PushUndoSnapshot("global-shadow");
        _config.ShowElementShadow = GlobalShadowCheck.IsChecked == true;
        foreach (var visual in _visuals)
        {
            visual.GlobalShowShadow = _config.ShowElementShadow;
            visual.ApplyConfig();
        }

        SaveConfig();
    }

    private void GlobalOutlineCheck_Checked(object sender, RoutedEventArgs e) => CommitGlobalOutline();

    private void GlobalOutlineCheck_Unchecked(object sender, RoutedEventArgs e) => CommitGlobalOutline();

    private void CommitGlobalOutline()
    {
        if (_loadingSettings)
        {
            return;
        }

        PushUndoSnapshot("global-outline");
        _config.ShowElementOutline = GlobalOutlineCheck.IsChecked == true;
        foreach (var visual in _visuals)
        {
            ApplyGlobalOutline(visual);
            visual.ApplyConfig();
        }

        SaveConfig();
    }

    private void OnGlobalOutlineColorCommitted(object? sender, EventArgs e)
    {
        if (_loadingSettings)
        {
            return;
        }

        var value = GlobalOutlineColorField.Text?.Trim();
        if (!OverlayVisual.TryParseColor(value, out _))
        {
            GlobalOutlineColorField.Text = _config.ElementOutlineColor;
            return;
        }

        PushUndoSnapshot("global-outline-color");
        _config.ElementOutlineColor = value!;
        foreach (var visual in _visuals)
        {
            ApplyGlobalOutline(visual);
            visual.ApplyConfig();
        }

        SaveConfig();
    }

    private void GlobalOutlineThicknessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings)
        {
            return;
        }

        PushUndoSnapshot("global-outline-thickness");
        _config.ElementOutlineThickness = GlobalOutlineThicknessSlider.Value;
        GlobalOutlineThicknessValueText.Text = $"{GlobalOutlineThicknessSlider.Value:0.0}";
        foreach (var visual in _visuals)
        {
            ApplyGlobalOutline(visual);
            visual.ApplyConfig();
        }

        SaveConfig();
    }

    /// <summary>Pushes the global outline settings (toggle, color, thickness) onto one visual.</summary>
    private void ApplyGlobalOutline(OverlayVisual visual)
    {
        visual.GlobalShowOutline = _config.ShowElementOutline;
        visual.OutlineColor = OverlayVisual.TryParseColor(_config.ElementOutlineColor, out var color)
            ? color
            : Colors.Black;
        visual.OutlineThickness = _config.ElementOutlineThickness;
    }

    private void AutoStartCheck_Checked(object sender, RoutedEventArgs e) => CommitAutoStart();

    private void AutoStartCheck_Unchecked(object sender, RoutedEventArgs e) => CommitAutoStart();

    private void CommitAutoStart()
    {
        if (_loadingSettings)
        {
            return;
        }

        SetAutoStart(AutoStartCheck.IsChecked == true);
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
    /// Fills the target-display combo from the current screens and the saved setting.
    /// The window already starts on the saved display (see the constructor), so the
    /// display is only re-applied when the user picks a different one. Idempotent —
    /// existing entries are cleared so display topology changes can repopulate it.
    /// </summary>
    private void PopulateDisplayCombo()
    {
        _loadingSettings = true;
        DisplayCombo.Items.Clear();
        var saved = _config.TargetDisplayDeviceName;
        var selectedIndex = 0;
        var matched = false;
        for (var i = 0; i < _screens.Length; i++)
        {
            var screen = _screens[i];
            DisplayCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{screen.DeviceName} ({screen.Bounds.Width}×{screen.Bounds.Height})",
                Tag = screen.DeviceName,
            });
            if (screen.DeviceName == saved)
            {
                selectedIndex = i;
                matched = true;
            }
        }

        if (!matched)
        {
            var currentIndex = Array.FindIndex(_screens, screen => screen.DeviceName == _currentDeviceName);
            if (currentIndex < 0)
            {
                currentIndex = Array.FindIndex(_screens, screen => screen.IsPrimary);
            }

            if (currentIndex >= 0)
            {
                selectedIndex = currentIndex;
            }
        }

        DisplayCombo.SelectedIndex = selectedIndex;
        _loadingSettings = false;
        if (_screens.Length > 0)
        {
            ApplyDisplay(_screens[selectedIndex]);
        }
    }

    /// <summary>
    /// Re-reads the display topology after a change: rebuilds the combo, follows the
    /// target display when its bounds moved, and falls back to the primary display
    /// (clearing the saved target) when the target no longer exists — so the overlay
    /// never stays off-screen after monitors are plugged or unplugged.
    /// </summary>
    private void RefreshDisplays()
    {
        var saved = _config.TargetDisplayDeviceName;
        _screens = DisplayEnumerator.GetScreens();
        if (saved.Length > 0 && !_screens.Any(screen => screen.DeviceName == saved))
        {
            _config.TargetDisplayDeviceName = "";
        }

        PopulateDisplayCombo();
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

    /// <summary>
    /// Moves the window and element coordinates to the given screen. Positions scale
    /// proportionally from the current bounds and clamp so nothing flies off-screen.
    /// All geometry is in WPF DIPs (see <see cref="DisplayEnumerator"/>).
    /// </summary>
    private void ApplyDisplay(ScreenInfo screen)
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

    private void ApplyManualLyrics_Click(object sender, RoutedEventArgs e)
    {
        ManualLyricsStatus.Text = _orchestrator.ApplyManualLyrics(ManualLyricsBox.Text);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}
