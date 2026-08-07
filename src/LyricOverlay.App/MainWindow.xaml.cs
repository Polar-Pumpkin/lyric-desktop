using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Imaging;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Startup;
using LyricOverlay.Core.YesPlayMusic;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using CheckBox = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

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
    private readonly PlayerApiClient _client;
    private readonly ProgressTracker _tracker;
    private readonly LyricsResolver _lyricsResolver;
    private readonly CoverImageCache _coverCache;
    private readonly IClock _clock;
    private readonly AutoStartManager _autoStartManager;
    private readonly string _autoStartValueName;

    private readonly List<OverlayVisual> _visuals = new();
    private readonly List<TitleArtistVisual> _titleArtistVisuals = new();
    private readonly List<VerticalLyricsVisual> _lyricsVisuals = new();
    private readonly List<KaraokeLineVisual> _karaokeVisuals = new();
    private readonly List<CoverVisual> _coverVisuals = new();
    private readonly List<ProgressVisual> _progressVisuals = new();
    private readonly List<string> _fontChoices = new()
    {
        "Microsoft YaHei UI",
        "Segoe UI",
        "Arial",
        "等线",
        "楷体",
        "宋体",
        "Consolas",
    };

    private CancellationTokenSource? _pollCts;
    private IntPtr _hwnd;
    private bool _editMode;
    private bool _loadingPanel;
    private bool _loadingSettings;
    private bool _loadingElementList;
    private bool _initialPolled;
    private bool _ypmAvailable;
    private PlayerPoll? _lastPoll;
    private OverlayVisual? _selected;
    private string? _lyricsTrackId;
    private bool _manualApplied;
    private LyricsDocument? _currentLyricsDocument;
    private Screen[] _screens = Array.Empty<Screen>();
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
        string autoStartValueName)
    {
        InitializeComponent();
        _config = config;
        _configStore = configStore;
        _client = client;
        _tracker = tracker;
        _lyricsResolver = lyricsResolver;
        _clock = clock;
        _coverCache = coverCache;
        _autoStartManager = autoStartManager;
        _autoStartValueName = autoStartValueName;

        var workArea = SystemParameters.WorkArea;
        _currentBounds = workArea;
        _currentDeviceName = Screen.PrimaryScreen?.DeviceName ?? "";
        _screens = Screen.AllScreens;

        var saved = _config.TargetDisplayDeviceName;
        var savedScreen = saved.Length > 0
            ? Array.Find(_screens, screen => screen.DeviceName == saved)
            : null;
        if (savedScreen is not null)
        {
            _currentBounds = ToRect(savedScreen.WorkingArea);
            _currentDeviceName = savedScreen.DeviceName;
        }
        else if (saved.Length > 0)
        {
            _config.TargetDisplayDeviceName = "";
            SaveConfig();
        }

        Left = _currentBounds.X;
        Top = _currentBounds.Y;
        Width = _currentBounds.Width;
        Height = _currentBounds.Height;

        FontFamilyCombo.ItemsSource = _fontChoices;
        ChineseFontFamilyCombo.ItemsSource = _fontChoices;
        NewElementTypeCombo.ItemsSource = ElementTypeChoices.Select(choice => choice.Label).ToList();
        NewElementTypeCombo.SelectedIndex = 0;

        SeedDefaultElementsIfMissing(_currentBounds);
        BuildElementVisuals();
        PopulateDisplayCombo();
        _loadingSettings = true;
        GlobalTranslationCheck.IsChecked = _config.ShowTranslation;
        AutoStartCheck.IsChecked = _config.AutoStart;
        _loadingSettings = false;
    }

    public void WakeUp()
    {
        Topmost = false;
        Topmost = true;
    }

    public void SaveConfig() => _configStore.Save(_config);

    public void DisposePolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
    }

    public void SetEditMode(bool enabled)
    {
        if (_editMode == enabled)
        {
            return;
        }

        _editMode = enabled;
        EditModeChanged?.Invoke(this, enabled);
        EditPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (!enabled)
        {
            Select(null);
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
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        CompositionTarget.Rendering += OnFrameRendering;
        StartPolling();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= OnFrameRendering;
        _pollCts?.Cancel();
        SaveConfig();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _editMode)
        {
            SetEditMode(false);
            e.Handled = true;
        }
    }

    private void SeedDefaultElementsIfMissing(Rect workArea)
    {
        if (_config.Seeded)
        {
            return;
        }

        foreach (var type in new[]
                 {
                     ElementTypes.TitleArtist,
                     ElementTypes.VerticalLyrics,
                     ElementTypes.Cover,
                     ElementTypes.Progress,
                     ElementTypes.KaraokeLine,
                 })
        {
            if (_config.Elements.Any(element => element.Type == type))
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

        OverlayCanvas.Children.Add(visual.Root);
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

        OverlayCanvas.Children.Remove(visual.Root);
    }

    private OverlayVisual? CreateVisual(ElementConfig element) => element.Type switch
    {
        ElementTypes.TitleArtist => new TitleArtistVisual(element, OverlayCanvas, SaveConfig),
        ElementTypes.VerticalLyrics => new VerticalLyricsVisual(element, OverlayCanvas, SaveConfig),
        ElementTypes.KaraokeLine => new KaraokeLineVisual(element, OverlayCanvas, SaveConfig),
        ElementTypes.Cover => new CoverVisual(element, OverlayCanvas, SaveConfig, _coverCache),
        ElementTypes.Progress => new ProgressVisual(element, OverlayCanvas, SaveConfig),
        _ => null,
    };

    private void OnFrameRendering(object? sender, EventArgs e)
    {
        var poll = _lastPoll;
        if (poll?.TrackId is null)
        {
            return;
        }

        var position = _tracker.PositionSecondsAtMonotonic(_clock.MonotonicMs);
        var duration = poll.DurationRaw * App.DurationToSecondsScale;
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

    private async void StartPolling()
    {
        _pollCts = new CancellationTokenSource();
        var ct = _pollCts.Token;
        try
        {
            while (true)
            {
                var poll = await _client.GetPlayerAsync(ct);
                OnPollResult(poll);
                await Task.Delay(PollInterval, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnPollResult(PlayerPoll? poll)
    {
        if (poll is null)
        {
            if (!_ypmAvailable && _initialPolled)
            {
                return;
            }

            _initialPolled = true;
            _ypmAvailable = false;
            _lastPoll = null;
            RefreshElementVisibility();
            BalloonRequested?.Invoke(this, "YesPlayMusic 未运行，歌词元素已隐藏");
            return;
        }

        var recovered = !_ypmAvailable;
        if (recovered)
        {
            _ypmAvailable = true;
            BalloonRequested?.Invoke(this, "YesPlayMusic 已连接");
        }

        var snapshot = new PlaybackSnapshot(poll.TrackId, poll.PositionRaw, _clock.MonotonicMs);
        var update = _tracker.Update(snapshot);
        if (update.TrackChanged || recovered)
        {
            ApplyTrack(poll);
        }
        else if (poll.TrackId is not null)
        {
            _lastPoll = poll;
        }
    }

    private void ApplyTrack(PlayerPoll poll)
    {
        _lastPoll = poll;
        var hasTrack = poll.TrackId is not null;
        var displayText = hasTrack ? poll.Title : "";
        var artistText = hasTrack ? string.Join(" / ", poll.Artists) : "";
        ManualTrackLabel.Text = hasTrack ? $"当前曲目：{poll.Title}" : "当前曲目：无";

        foreach (var visual in _titleArtistVisuals)
        {
            visual.TitleText.Text = displayText;
            visual.ArtistText.Text = artistText;
        }

        foreach (var visual in _coverVisuals)
        {
            visual.SetCoverUrl(poll.PicUrl);
        }

        SetLyricsDocument(null);

        if (hasTrack)
        {
            ResolveLyricsForTrack(new LyricsTrack(poll.TrackId!, poll.Title, artistText));
        }
    }

    private async void ResolveLyricsForTrack(LyricsTrack track)
    {
        _lyricsTrackId = track.TrackId;
        _manualApplied = false;
        var ct = _pollCts?.Token ?? CancellationToken.None;
        try
        {
            var resolution = await _lyricsResolver.ResolveAsync(track, DateTime.UtcNow, ct);
            if (ct.IsCancellationRequested || _lyricsTrackId != track.TrackId || _manualApplied)
            {
                return;
            }

            if (resolution.Failed)
            {
                BalloonRequested?.Invoke(this, "歌词获取失败，歌词已隐藏");
                return;
            }

            if (resolution.Document is null)
            {
                BalloonRequested?.Invoke(this, "该曲目暂无歌词");
                return;
            }

            SetLyricsDocument(resolution.Document);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!ct.IsCancellationRequested)
            {
                BalloonRequested?.Invoke(this, "歌词缓存读写失败");
            }
        }
    }

    private void RefreshElementVisibility()
    {
        var hasTrack = _lastPoll?.TrackId is not null;
        foreach (var visual in _visuals)
        {
            visual.RefreshVisibility(_ypmAvailable, hasTrack);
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

    private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editMode && _selected is not null)
        {
            Select(null);
            e.Handled = true;
        }
    }

    private void Select(OverlayVisual? visual)
    {
        _selected = visual;
        foreach (var candidate in _visuals)
        {
            candidate.SetSelected(_editMode && candidate == visual);
        }

        SyncListSelection();
        if (visual is null)
        {
            SelectedElementLabel.Text = "未选中元素";
            return;
        }

        SyncPanel(visual);
    }

    private void SyncListSelection()
    {
        _loadingElementList = true;
        foreach (var itemObject in ElementListBox.Items)
        {
            var item = (ListBoxItem)itemObject;
            item.IsSelected = item.Tag == _selected;
        }

        _loadingElementList = false;
    }

    private void ElementListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingElementList)
        {
            return;
        }

        Select(((ListBoxItem?)ElementListBox.SelectedItem)?.Tag as OverlayVisual);
    }

    private void RebuildElementList()
    {
        _loadingElementList = true;
        ElementListBox.Items.Clear();
        foreach (var visual in _visuals)
        {
            ElementListBox.Items.Add(CreateElementListItem(visual));
        }

        _loadingElementList = false;
        SyncListSelection();
    }

    private ListBoxItem CreateElementListItem(OverlayVisual visual)
    {
        var check = new CheckBox
        {
            IsChecked = visual.Config.Visible,
            Tag = visual,
            VerticalAlignment = VerticalAlignment.Center,
        };
        check.Click += ElementVisibility_Click;
        var label = new TextBlock
        {
            Text = visual.DisplayName,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        stack.Children.Add(check);
        stack.Children.Add(label);
        return new ListBoxItem { Content = stack, Tag = visual };
    }

    private void ElementVisibility_Click(object sender, RoutedEventArgs e)
    {
        var check = (CheckBox)sender;
        if (check.Tag is not OverlayVisual visual)
        {
            return;
        }

        visual.Config.Visible = check.IsChecked == true;
        if (_selected == visual && !_loadingPanel)
        {
            VisibleCheck.IsChecked = visual.Config.Visible;
        }

        RefreshElementVisibility();
        SaveConfig();
    }

    private void UpdateListCheckState(OverlayVisual visual)
    {
        foreach (var itemObject in ElementListBox.Items)
        {
            var item = (ListBoxItem)itemObject;
            if (item.Tag != visual)
            {
                continue;
            }

            if (item.Content is StackPanel { Children.Count: > 0 } stack && stack.Children[0] is CheckBox check)
            {
                check.IsChecked = visual.Config.Visible;
            }

            return;
        }
    }

    private void AddElement_Click(object sender, RoutedEventArgs e)
    {
        if (NewElementTypeCombo.SelectedIndex < 0)
        {
            return;
        }

        var type = ElementTypeChoices[NewElementTypeCombo.SelectedIndex].Type;
        var element = ElementFactory.CreateElement(
            type, _config.Elements.Select(existing => existing.Id), _currentBounds.Width, _currentBounds.Height);
        if (element is null)
        {
            return;
        }

        _config.Elements.Add(element);
        var visual = CreateVisual(element);
        if (visual is null)
        {
            _config.Elements.Remove(element);
            return;
        }

        RegisterVisual(visual);
        SeedVisualFromCurrentTrack(visual);
        RebuildElementList();
        Select(visual);
        RefreshElementVisibility();
        SaveConfig();
    }

    private void DeleteElement_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not null)
        {
            DeleteElement(_selected);
        }
    }

    private void DeleteElement(OverlayVisual visual)
    {
        if (!_visuals.Remove(visual))
        {
            return;
        }

        UnregisterVisual(visual);
        _config.Elements.Remove(visual.Config);
        Select(null);
        RebuildElementList();
        RefreshElementVisibility();
        SaveConfig();
    }

    /// <summary>
    /// Feeds a freshly added visual the current track state (title, cover, lyrics document)
    /// so it shows content immediately instead of waiting for the next track change.
    /// </summary>
    private void SeedVisualFromCurrentTrack(OverlayVisual visual)
    {
        var poll = _lastPoll;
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

    private static readonly (string Type, string Label)[] ElementTypeChoices =
    {
        (ElementTypes.Cover, "封面"),
        (ElementTypes.TitleArtist, "标题+作者"),
        (ElementTypes.Progress, "进度"),
        (ElementTypes.VerticalLyrics, "多行歌词"),
        (ElementTypes.KaraokeLine, "卡拉 OK"),
    };

    private void SyncPanel(OverlayVisual visual)
    {
        _loadingPanel = true;
        var type = visual.Config.Type;
        var isLyrics = type == ElementTypes.VerticalLyrics;
        var isKaraoke = type == ElementTypes.KaraokeLine;
        var isCover = type == ElementTypes.Cover;
        var isProgress = type == ElementTypes.Progress;
        var isTitleArtist = type == ElementTypes.TitleArtist;
        SelectedElementLabel.Text = visual.DisplayName;
        AlignmentPanelSection.Visibility = isLyrics || isKaraoke || isTitleArtist ? Visibility.Visible : Visibility.Collapsed;
        LyricsPanelSection.Visibility = isLyrics ? Visibility.Visible : Visibility.Collapsed;
        KaraokePanelSection.Visibility = isKaraoke ? Visibility.Visible : Visibility.Collapsed;
        FontPanelSection.Visibility = isCover ? Visibility.Collapsed : Visibility.Visible;
        CoverPanelSection.Visibility = isCover ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelSection.Visibility = isProgress ? Visibility.Visible : Visibility.Collapsed;
        TitlePanelSection.Visibility = isTitleArtist ? Visibility.Visible : Visibility.Collapsed;

        OpacitySlider.Value = visual.Config.Opacity;
        VisibleCheck.IsChecked = visual.Config.Visible;
        FontSizeSlider.Value = visual.Config.FontSize;
        FontFamilyCombo.Text = visual.Config.FontFamily;
        ChineseFontFamilyCombo.Text = visual.Config.ChineseFontFamily;
        FontWeightCombo.SelectedIndex = Math.Max(0, Array.IndexOf(FontWeightValues, visual.Config.FontWeight));
        ItalicCheck.IsChecked = visual.Config.FontStyle == "Italic";
        FontColorBox.Text = visual.Config.FontColor;
        UpdateColorSwatch(FontColorSwatch, visual.Config.FontColor);

        if (isLyrics)
        {
            AlignmentCombo.SelectedIndex = Math.Max(0, Array.IndexOf(AlignmentValues, visual.Config.Alignment));
            LyricsHeightSlider.Value = visual.Config.Height > 0 ? visual.Config.Height : ElementConfig.DefaultViewportHeight;
            LyricsHeightValueText.Text = $"{LyricsHeightSlider.Value:0}";
            LineSpacingSlider.Value = visual.Config.LineSpacing;
            MaxWidthSlider.Value = visual.Config.MaxWidth;
            ShowTranslationCheck.IsChecked = visual.Config.ShowTranslation;
            CurrentLineScaleSlider.Value = visual.Config.CurrentLineScale;
        }
        else if (isKaraoke)
        {
            AlignmentCombo.SelectedIndex = Math.Max(0, Array.IndexOf(AlignmentValues, visual.Config.Alignment));
            KaraokeTransitionCombo.SelectedIndex = Math.Max(0, Array.IndexOf(KaraokeTransitionValues, visual.Config.KaraokeTransition));
            KaraokeColorBox.Text = visual.Config.KaraokeColor;
            UpdateColorSwatch(KaraokeColorSwatch, visual.Config.KaraokeColor);
            KaraokeRemainingColorBox.Text = visual.Config.KaraokeRemainingColor;
            UpdateColorSwatch(KaraokeRemainingColorSwatch, visual.Config.KaraokeRemainingColor);
            KaraokeMaxWidthSlider.Value = visual.Config.MaxWidth;
        }
        else if (isTitleArtist)
        {
            AlignmentCombo.SelectedIndex = Math.Max(0, Array.IndexOf(AlignmentValues, visual.Config.Alignment));
            TitleWidthSlider.Value = visual.Config.Width > 0 ? visual.Config.Width : ElementConfig.DefaultTitleWidth;
            TitleWidthValueText.Text = $"{TitleWidthSlider.Value:0}";
        }
        else if (isCover)
        {
            WidthSlider.Value = visual.Config.Width > 0 ? visual.Config.Width : CoverVisual.DefaultSize;
            HeightSlider.Value = visual.Config.Height > 0 ? visual.Config.Height : CoverVisual.DefaultSize;
        }
        else if (isProgress)
        {
            ShowProgressBarCheck.IsChecked = visual.Config.ShowProgressBar;
            BarWidthSlider.Value = visual.Config.BarWidth;
        }

        _loadingPanel = false;
    }

    /// <summary>Runs an edit-panel commit: applies the mutation to the selected element, re-applies
    /// the element, and persists. Returns false when nothing is selected or the panel is loading.</summary>
    private bool CommitSelectedConfig(Action<OverlayVisual> apply)
    {
        var selected = _selected;
        if (_loadingPanel || selected is null)
        {
            return false;
        }

        apply(selected);
        selected.ApplyConfig();
        SaveConfig();
        return true;
    }

    private void VisibleCheck_Checked(object sender, RoutedEventArgs e) => CommitVisibility();

    private void VisibleCheck_Unchecked(object sender, RoutedEventArgs e) => CommitVisibility();

    private void CommitVisibility()
    {
        if (CommitSelectedConfig(selected =>
            {
                selected.Config.Visible = VisibleCheck.IsChecked == true;
                UpdateListCheckState(selected);
            }))
        {
            RefreshElementVisibility();
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.Opacity = OpacitySlider.Value;
            OpacityValueText.Text = $"{OpacitySlider.Value:0.00}";
        });

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.FontSize = FontSizeSlider.Value;
            FontSizeValueText.Text = $"{FontSizeSlider.Value:0}";
        });

    private void FontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => CommitFontFamily();

    private void FontFamilyCombo_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitFontFamily();
            e.Handled = true;
        }
    }

    private void CommitFontFamily()
    {
        var name = FontFamilyCombo.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        CommitSelectedConfig(selected =>
        {
            selected.Config.FontFamily = name;
        });
    }

    private void ChineseFontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => CommitChineseFontFamily();

    private void ChineseFontFamilyCombo_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitChineseFontFamily();
            e.Handled = true;
        }
    }

    private void CommitChineseFontFamily()
    {
        var name = ChineseFontFamilyCombo.Text?.Trim() ?? "";
        CommitSelectedConfig(selected => selected.Config.ChineseFontFamily = name);
    }

    private void FontWeightCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FontWeightCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = FontWeightValues[FontWeightCombo.SelectedIndex];
        CommitSelectedConfig(selected => selected.Config.FontWeight = value);
    }

    private void ItalicCheck_Checked(object sender, RoutedEventArgs e) => CommitItalic();

    private void ItalicCheck_Unchecked(object sender, RoutedEventArgs e) => CommitItalic();

    private void CommitItalic()
        => CommitSelectedConfig(selected =>
            selected.Config.FontStyle = ItalicCheck.IsChecked == true ? "Italic" : "Normal");

    private void PresetPositionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPanel || PresetPositionCombo.SelectedIndex < 0)
        {
            return;
        }

        var preset = PresetPositions[PresetPositionCombo.SelectedIndex];
        PresetPositionCombo.SelectedIndex = -1;
        CommitSelectedConfig(selected => selected.ApplyPresetPosition(preset));
    }

    private void FontColorBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitColor();
            e.Handled = true;
        }
    }

    private void FontColorBox_LostFocus(object sender, RoutedEventArgs e) => CommitColor();

    private void CommitColor()
    {
        var value = FontColorBox.Text?.Trim();
        if (!OverlayVisual.TryParseColor(value, out _))
        {
            if (_selected is not null)
            {
                FontColorBox.Text = _selected.Config.FontColor;
            }

            return;
        }

        var color = value!;
        CommitSelectedConfig(selected =>
        {
            selected.Config.FontColor = color;
            UpdateColorSwatch(FontColorSwatch, color);
        });
    }

    private void UpdateColorSwatch(Border swatch, string color)
    {
        if (OverlayVisual.TryParseColor(color, out var parsed))
        {
            swatch.Background = new SolidColorBrush(parsed);
        }
    }

    private void KaraokeColorBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitKaraokeColor();
            e.Handled = true;
        }
    }

    private void KaraokeColorBox_LostFocus(object sender, RoutedEventArgs e) => CommitKaraokeColor();

    private void CommitKaraokeColor()
        => CommitColorBox(KaraokeColorBox, KaraokeColorSwatch,
            config => config.KaraokeColor, (config, color) => config.KaraokeColor = color);

    private void KaraokeRemainingColorBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitKaraokeRemainingColor();
            e.Handled = true;
        }
    }

    private void KaraokeRemainingColorBox_LostFocus(object sender, RoutedEventArgs e) => CommitKaraokeRemainingColor();

    private void CommitKaraokeRemainingColor()
        => CommitColorBox(KaraokeRemainingColorBox, KaraokeRemainingColorSwatch,
            config => config.KaraokeRemainingColor, (config, color) => config.KaraokeRemainingColor = color);

    /// <summary>
    /// Shared color-box commit: parses the box text, reverts to the current value when
    /// invalid, otherwise commits the color to the element config and updates its swatch.
    /// </summary>
    private void CommitColorBox(
        TextBox box, Border swatch,
        Func<ElementConfig, string> get, Action<ElementConfig, string> set)
    {
        var value = box.Text?.Trim();
        if (!OverlayVisual.TryParseColor(value, out _))
        {
            if (_selected is not null)
            {
                box.Text = get(_selected.Config);
            }

            return;
        }

        var color = value!;
        CommitSelectedConfig(selected =>
        {
            set(selected.Config, color);
            UpdateColorSwatch(swatch, color);
        });
    }

    private void KaraokeMaxWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitMaxWidthValue(KaraokeMaxWidthSlider, KaraokeMaxWidthValueText);

    private void KaraokeTransitionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (KaraokeTransitionCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = KaraokeTransitionValues[KaraokeTransitionCombo.SelectedIndex];
        CommitSelectedConfig(selected => selected.Config.KaraokeTransition = value);
    }

    private void MaxWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitMaxWidthValue(MaxWidthSlider, MaxWidthValueText);

    /// <summary>Shared max-width commit for the vertical lyrics and karaoke sliders.</summary>
    private void CommitMaxWidthValue(Slider slider, TextBlock valueText)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.MaxWidth = slider.Value;
            valueText.Text = $"{slider.Value:0}";
        });

    private void LineSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.LineSpacing = LineSpacingSlider.Value;
            LineSpacingValueText.Text = $"{LineSpacingSlider.Value:0}";
        });

    private void LyricsHeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.Height = LyricsHeightSlider.Value;
            LyricsHeightValueText.Text = $"{LyricsHeightSlider.Value:0}";
        });

    private void TitleWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.Width = TitleWidthSlider.Value;
            TitleWidthValueText.Text = $"{TitleWidthSlider.Value:0}";
        });

    private void AlignmentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AlignmentCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = AlignmentValues[AlignmentCombo.SelectedIndex];
        CommitSelectedConfig(selected => selected.Config.Alignment = value);
    }

    private void ShowTranslationCheck_Checked(object sender, RoutedEventArgs e) => CommitShowTranslation();

    private void ShowTranslationCheck_Unchecked(object sender, RoutedEventArgs e) => CommitShowTranslation();

    private void CommitShowTranslation()
        => CommitSelectedConfig(selected => selected.Config.ShowTranslation = ShowTranslationCheck.IsChecked == true);

    private void CurrentLineScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.CurrentLineScale = CurrentLineScaleSlider.Value;
            CurrentLineScaleValueText.Text = $"{CurrentLineScaleSlider.Value:0.00}";
        });

    private void WidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.Width = WidthSlider.Value;
            WidthValueText.Text = $"{WidthSlider.Value:0}";
        });

    private void HeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.Height = HeightSlider.Value;
            HeightValueText.Text = $"{HeightSlider.Value:0}";
        });

    private void ShowProgressBarCheck_Checked(object sender, RoutedEventArgs e) => CommitShowProgressBar();

    private void ShowProgressBarCheck_Unchecked(object sender, RoutedEventArgs e) => CommitShowProgressBar();

    private void CommitShowProgressBar()
        => CommitSelectedConfig(selected => selected.Config.ShowProgressBar = ShowProgressBarCheck.IsChecked == true);

    private void BarWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.BarWidth = BarWidthSlider.Value;
            BarWidthValueText.Text = $"{BarWidthSlider.Value:0}";
        });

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
    /// display is only re-applied when the user picks a different one.
    /// </summary>
    private void PopulateDisplayCombo()
    {
        _loadingSettings = true;
        var saved = _config.TargetDisplayDeviceName;
        var selectedIndex = 0;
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
    /// Moves the window and element coordinates to the given screen. Positions scale
    /// proportionally from the current bounds and clamp so nothing flies off-screen.
    /// Coordinates are in the virtualized system-DPI space shared by
    /// <see cref="Screen"/> and WPF DIPs (the app is not per-monitor-DPI aware).
    /// </summary>
    private void ApplyDisplay(Screen screen)
    {
        if (screen.DeviceName == _currentDeviceName)
        {
            return;
        }

        var newBounds = ToRect(screen.WorkingArea);
        var oldBounds = _currentBounds;
        foreach (var element in _config.Elements)
        {
            var (x, y) = DisplayLayout.MigratePosition(
                element.X, element.Y, element.Width, element.Height,
                oldBounds.Width, oldBounds.Height,
                newBounds.Width, newBounds.Height);
            element.X = x;
            element.Y = y;
        }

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
        SaveConfig();
    }

    private static Rect ToRect(System.Drawing.Rectangle area)
        => new(area.X, area.Y, area.Width, area.Height);

    private void SetLyricsDocument(LyricsDocument? document)
    {
        _currentLyricsDocument = document;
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

    private void ApplyManualLyrics_Click(object sender, RoutedEventArgs e)
    {
        var poll = _lastPoll;
        if (poll?.TrackId is null)
        {
            ManualLyricsStatus.Text = "当前没有播放曲目，无法应用歌词";
            return;
        }

        var document = _lyricsResolver.ApplyManualLyrics(poll.TrackId, ManualLyricsBox.Text, DateTime.UtcNow);
        if (document is null)
        {
            ManualLyricsStatus.Text = "歌词无效：未找到带时间戳的行";
            return;
        }

        _manualApplied = true;
        _lyricsTrackId = poll.TrackId;
        SetLyricsDocument(document);
        ManualLyricsStatus.Text = $"已应用到「{poll.Title}」";
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private static readonly string[] AlignmentValues = { "Left", "Center", "Right" };

    private static readonly string[] FontWeightValues = { "Normal", "Light", "SemiBold", "Bold" };

    private static readonly string[] KaraokeTransitionValues = { "None", "Fade", "SlideUp", "SlideLeft" };

    private static readonly PresetPosition[] PresetPositions =
    {
        PresetPosition.TopLeft, PresetPosition.TopCenter, PresetPosition.TopRight,
        PresetPosition.MiddleLeft, PresetPosition.Center, PresetPosition.MiddleRight,
        PresetPosition.BottomLeft, PresetPosition.BottomCenter, PresetPosition.BottomRight,
    };
}
