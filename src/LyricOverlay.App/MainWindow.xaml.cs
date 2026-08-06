using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using LyricOverlay.Core.Configuration;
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
    private readonly IClock _clock;

    private readonly List<TitleArtistVisual> _titleArtistVisuals = new();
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
    private TitleArtistVisual? _selected;
    private TitleArtistVisual? _dragging;
    private Point _dragStart;
    private double _dragOriginX;
    private double _dragOriginY;

    public event EventHandler<string>? BalloonRequested;

    /// <summary>Raised whenever edit mode is entered or exited (tray toggle or Esc).</summary>
    public event EventHandler<bool>? EditModeChanged;

    public MainWindow(
        AppConfig config,
        ConfigStore configStore,
        PlayerApiClient client,
        ProgressTracker tracker,
        IClock clock)
    {
        InitializeComponent();
        _config = config;
        _configStore = configStore;
        _client = client;
        _tracker = tracker;
        _clock = clock;

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left;
        Top = workArea.Top;
        Width = workArea.Width;
        Height = workArea.Height;

        FontFamilyCombo.ItemsSource = _fontChoices;

        SeedDefaultElementIfMissing(workArea);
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

    private void OnLoaded(object sender, RoutedEventArgs e) => StartPolling();

    private void OnClosed(object? sender, EventArgs e)
    {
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

    private void SeedDefaultElementIfMissing(Rect workArea)
    {
        if (_config.Elements.Any(element => element.Type == ElementTypes.TitleArtist))
        {
            return;
        }

        _config.Elements.Add(new ElementConfig
        {
            Id = "title-artist-1",
            Type = ElementTypes.TitleArtist,
            X = workArea.Width / 2 - 250,
            Y = workArea.Height * 0.72,
        });
        SaveConfig();
    }

    private void BuildElementVisuals()
    {
        foreach (var element in _config.Elements)
        {
            if (element.Type != ElementTypes.TitleArtist)
            {
                continue;
            }

            var visual = CreateTitleArtistVisual(element);
            _titleArtistVisuals.Add(visual);
            OverlayCanvas.Children.Add(visual.Root);
            ApplyElementConfig(visual);
        }
    }

    private TitleArtistVisual CreateTitleArtistVisual(ElementConfig config)
    {
        var titleText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Left,
        };
        var artistText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Left,
        };
        var contentStack = new StackPanel();
        contentStack.Children.Add(titleText);
        contentStack.Children.Add(artistText);

        var content = new Border
        {
            Background = Brushes.Transparent,
            Child = contentStack,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 6,
                ShadowDepth = 1,
                Opacity = 0.6,
            },
        };

        var selectionBox = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0xFF, 0x44, 0xAA, 0xFF)),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            RadiusX = 3,
            RadiusY = 3,
            Margin = new Thickness(-7),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        var root = new Grid();
        root.Children.Add(content);
        root.Children.Add(selectionBox);

        var visual = new TitleArtistVisual
        {
            Config = config,
            Root = root,
            SelectionBox = selectionBox,
            TitleText = titleText,
            ArtistText = artistText,
        };

        root.MouseLeftButtonDown += (_, e) => BeginDrag(visual, e);
        root.MouseMove += (_, e) => ContinueDrag(visual, e);
        root.MouseLeftButtonUp += (_, _) => EndDrag(visual);
        return visual;
    }

    private void ApplyElementConfig(TitleArtistVisual visual)
    {
        var config = visual.Config;
        var brush = ParseColor(config.FontColor);
        var family = new FontFamily(config.FontFamily);

        visual.TitleText.FontFamily = family;
        visual.TitleText.FontSize = config.FontSize;
        visual.TitleText.Foreground = brush;
        visual.ArtistText.FontFamily = family;
        visual.ArtistText.FontSize = config.FontSize * 0.7;
        visual.ArtistText.Foreground = brush;

        visual.Root.Opacity = config.Opacity;
        Canvas.SetLeft(visual.Root, config.X);
        Canvas.SetTop(visual.Root, config.Y);

        visual.Root.Visibility = ShouldShowElement(visual) ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool ShouldShowElement(TitleArtistVisual visual)
        => _ypmAvailable && _lastPoll?.TrackId is not null && visual.Config.Visible;

    private static Brush ParseColor(string value)
    {
        return TryParseColor(value, out var color) ? new SolidColorBrush(color) : Brushes.White;
    }

    private static bool TryParseColor(string? value, out Color color)
    {
        try
        {
            color = (Color)ColorConverter.ConvertFromString(value);
            return true;
        }
        catch (FormatException)
        {
            color = Colors.White;
            return false;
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
            SetElementsVisible(false);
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
    }

    private void ApplyTrack(PlayerPoll poll)
    {
        _lastPoll = poll;
        var hasTrack = poll.TrackId is not null;
        var displayText = hasTrack ? poll.Title : "";
        var artistText = hasTrack ? string.Join(" / ", poll.Artists) : "";

        foreach (var visual in _titleArtistVisuals)
        {
            visual.TitleText.Text = displayText;
            visual.ArtistText.Text = artistText;
            visual.Root.Visibility = ShouldShowElement(visual) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void SetElementsVisible(bool visible)
    {
        foreach (var visual in _titleArtistVisuals)
        {
            visual.Root.Visibility = visible && ShouldShowElement(visual)
                ? Visibility.Visible
                : Visibility.Collapsed;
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

    private void BeginDrag(TitleArtistVisual visual, MouseButtonEventArgs e)
    {
        if (!_editMode)
        {
            return;
        }

        e.Handled = true;
        _dragging = visual;
        _dragStart = e.GetPosition(OverlayCanvas);
        _dragOriginX = visual.Config.X;
        _dragOriginY = visual.Config.Y;
        Select(visual);
        visual.Root.CaptureMouse();
    }

    private void ContinueDrag(TitleArtistVisual visual, MouseEventArgs e)
    {
        if (_dragging is null || _dragging != visual || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(OverlayCanvas);
        var delta = current - _dragStart;
        var x = Clamp(_dragOriginX + delta.X, 0, Math.Max(0, OverlayCanvas.ActualWidth - visual.Root.ActualWidth));
        var y = Clamp(_dragOriginY + delta.Y, 0, Math.Max(0, OverlayCanvas.ActualHeight - visual.Root.ActualHeight));
        visual.Config.X = x;
        visual.Config.Y = y;
        Canvas.SetLeft(visual.Root, x);
        Canvas.SetTop(visual.Root, y);
    }

    private void EndDrag(TitleArtistVisual visual)
    {
        if (_dragging != visual)
        {
            return;
        }

        _dragging = null;
        visual.Root.ReleaseMouseCapture();
        SaveConfig();
    }

    private static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);

    private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editMode && _selected is not null)
        {
            Select(null);
            e.Handled = true;
        }
    }

    private void Select(TitleArtistVisual? visual)
    {
        _selected = visual;
        foreach (var candidate in _titleArtistVisuals)
        {
            candidate.SelectionBox.Visibility =
                _editMode && candidate == visual ? Visibility.Visible : Visibility.Collapsed;
        }

        if (visual is null)
        {
            SelectedElementLabel.Text = "未选中元素";
            return;
        }

        SyncPanel(visual.Config);
    }

    private void SyncPanel(ElementConfig config)
    {
        _loadingPanel = true;
        SelectedElementLabel.Text = $"标题+作者（{config.Id}）";
        OpacitySlider.Value = config.Opacity;
        FontSizeSlider.Value = config.FontSize;
        FontFamilyCombo.Text = config.FontFamily;
        FontColorBox.Text = config.FontColor;
        UpdateColorSwatch(config.FontColor);
        _loadingPanel = false;
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingPanel || _selected is null)
        {
            return;
        }

        _selected.Config.Opacity = OpacitySlider.Value;
        ApplyElementConfig(_selected);
        OpacityValueText.Text = $"{OpacitySlider.Value:0.00}";
        SaveConfig();
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingPanel || _selected is null)
        {
            return;
        }

        _selected.Config.FontSize = FontSizeSlider.Value;
        ApplyElementConfig(_selected);
        FontSizeValueText.Text = $"{FontSizeSlider.Value:0}";
        SaveConfig();
    }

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
        if (_loadingPanel || _selected is null)
        {
            return;
        }

        var name = FontFamilyCombo.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        _selected.Config.FontFamily = name;
        ApplyElementConfig(_selected);
        SaveConfig();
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
        if (_loadingPanel || _selected is null)
        {
            return;
        }

        var value = FontColorBox.Text?.Trim();
        if (!TryParseColor(value, out _))
        {
            FontColorBox.Text = _selected.Config.FontColor;
            return;
        }

        var color = value!;
        _selected.Config.FontColor = color;
        ApplyElementConfig(_selected);
        UpdateColorSwatch(color);
        SaveConfig();
    }

    private void UpdateColorSwatch(string color)
    {
        if (TryParseColor(color, out var parsed))
        {
            FontColorSwatch.Background = new SolidColorBrush(parsed);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private sealed class TitleArtistVisual
    {
        public required ElementConfig Config { get; init; }
        public required Grid Root { get; init; }
        public required Rectangle SelectionBox { get; init; }
        public required TextBlock TitleText { get; init; }
        public required TextBlock ArtistText { get; init; }
    }
}
