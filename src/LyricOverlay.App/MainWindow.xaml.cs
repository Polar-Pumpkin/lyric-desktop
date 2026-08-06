using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Imaging;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.YesPlayMusic;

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

    private readonly List<OverlayVisual> _visuals = new();
    private readonly List<TitleArtistVisual> _titleArtistVisuals = new();
    private readonly List<VerticalLyricsVisual> _lyricsVisuals = new();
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
    private bool _initialPolled;
    private bool _ypmAvailable;
    private PlayerPoll? _lastPoll;
    private OverlayVisual? _selected;
    private string? _lyricsTrackId;
    private bool _manualApplied;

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
        CoverImageCache coverCache)
    {
        InitializeComponent();
        _config = config;
        _configStore = configStore;
        _client = client;
        _tracker = tracker;
        _lyricsResolver = lyricsResolver;
        _clock = clock;
        _coverCache = coverCache;

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left;
        Top = workArea.Top;
        Width = workArea.Width;
        Height = workArea.Height;

        FontFamilyCombo.ItemsSource = _fontChoices;

        SeedDefaultElementsIfMissing(workArea);
        BuildElementVisuals();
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
        var changed = false;
        if (!_config.Elements.Any(element => element.Type == ElementTypes.TitleArtist))
        {
            _config.Elements.Add(new ElementConfig
            {
                Id = "title-artist-1",
                Type = ElementTypes.TitleArtist,
                X = workArea.Width / 2 - 250,
                Y = workArea.Height * 0.72,
            });
            changed = true;
        }

        if (!_config.Elements.Any(element => element.Type == ElementTypes.VerticalLyrics))
        {
            _config.Elements.Add(new ElementConfig
            {
                Id = "vertical-lyrics-1",
                Type = ElementTypes.VerticalLyrics,
                X = workArea.Width / 2 - ElementConfig.DefaultMaxWidth / 2,
                Y = workArea.Height * 0.42,
            });
            changed = true;
        }

        if (!_config.Elements.Any(element => element.Type == ElementTypes.Cover))
        {
            _config.Elements.Add(new ElementConfig
            {
                Id = "cover-1",
                Type = ElementTypes.Cover,
                X = workArea.Width - CoverVisual.DefaultSize - 40,
                Y = 40,
                Width = CoverVisual.DefaultSize,
                Height = CoverVisual.DefaultSize,
            });
            changed = true;
        }

        if (!_config.Elements.Any(element => element.Type == ElementTypes.Progress))
        {
            _config.Elements.Add(new ElementConfig
            {
                Id = "progress-1",
                Type = ElementTypes.Progress,
                X = workArea.Width / 2 - ElementConfig.DefaultBarWidth / 2,
                Y = workArea.Height * 0.82,
            });
            changed = true;
        }

        if (changed)
        {
            SaveConfig();
        }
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

            _visuals.Add(visual);
            if (visual is TitleArtistVisual titleArtist)
            {
                _titleArtistVisuals.Add(titleArtist);
            }
            else if (visual is VerticalLyricsVisual lyrics)
            {
                _lyricsVisuals.Add(lyrics);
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
    }

    private OverlayVisual? CreateVisual(ElementConfig element) => element.Type switch
    {
        ElementTypes.TitleArtist => new TitleArtistVisual(element, OverlayCanvas, SaveConfig),
        ElementTypes.VerticalLyrics => new VerticalLyricsVisual(element, OverlayCanvas, SaveConfig),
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

        if (visual is null)
        {
            SelectedElementLabel.Text = "未选中元素";
            return;
        }

        SyncPanel(visual);
    }

    private void SyncPanel(OverlayVisual visual)
    {
        _loadingPanel = true;
        var type = visual.Config.Type;
        var isLyrics = type == ElementTypes.VerticalLyrics;
        var isCover = type == ElementTypes.Cover;
        var isProgress = type == ElementTypes.Progress;
        SelectedElementLabel.Text = visual.DisplayName;
        LyricsPanelSection.Visibility = isLyrics ? Visibility.Visible : Visibility.Collapsed;
        FontPanelSection.Visibility = isCover ? Visibility.Collapsed : Visibility.Visible;
        CoverPanelSection.Visibility = isCover ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelSection.Visibility = isProgress ? Visibility.Visible : Visibility.Collapsed;

        OpacitySlider.Value = visual.Config.Opacity;
        VisibleCheck.IsChecked = visual.Config.Visible;
        FontSizeSlider.Value = visual.Config.FontSize;
        FontFamilyCombo.Text = visual.Config.FontFamily;
        FontColorBox.Text = visual.Config.FontColor;
        UpdateColorSwatch(visual.Config.FontColor);

        if (isLyrics)
        {
            LineSpacingSlider.Value = visual.Config.LineSpacing;
            AlignmentCombo.SelectedIndex = Math.Max(0, Array.IndexOf(AlignmentValues, visual.Config.Alignment));
            MaxWidthSlider.Value = visual.Config.MaxWidth;
            ShowTranslationCheck.IsChecked = visual.Config.ShowTranslation;
            CurrentLineScaleSlider.Value = visual.Config.CurrentLineScale;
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
        if (CommitSelectedConfig(selected => selected.Config.Visible = VisibleCheck.IsChecked == true))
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
            UpdateColorSwatch(color);
        });
    }

    private void UpdateColorSwatch(string color)
    {
        if (OverlayVisual.TryParseColor(color, out var parsed))
        {
            FontColorSwatch.Background = new SolidColorBrush(parsed);
        }
    }

    private void LineSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.LineSpacing = LineSpacingSlider.Value;
            LineSpacingValueText.Text = $"{LineSpacingSlider.Value:0}";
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

    private void MaxWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.MaxWidth = MaxWidthSlider.Value;
            MaxWidthValueText.Text = $"{MaxWidthSlider.Value:0}";
        });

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

    private void SetLyricsDocument(LyricsDocument? document)
    {
        foreach (var visual in _lyricsVisuals)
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
}
