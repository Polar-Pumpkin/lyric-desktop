using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Presentation;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace LyricOverlay.App;

/// <summary>
/// Edit-mode canvas surface: the mode chrome (banner, edge vignette, optional preview
/// background), multi-selection with marquee and ctrl+click, the batch align/distribute
/// toolbar, keyboard commands (nudge, delete, duplicate, undo), per-element context menus,
/// layer z-order, the live size label, and the sample content that keeps every element
/// visible and editable while the player is offline.
/// </summary>
public partial class MainWindow
{
    private const double NudgeStep = 1;
    private const double NudgeLargeStep = 10;
    private const double VignetteThickness = 48;
    private const double MinMarqueeDrag = 4;

    private readonly List<OverlayVisual> _multiSelection = new();
    private readonly List<Rectangle> _vignetteEdges = new();
    private readonly EditUndoStack _undoStack;

    private Border? _previewBackground;
    private Border? _editBanner;
    private Border? _alignToolbar;
    private TextBlock? _sizeLabel;
    private string? _lastSizeLabel;
    private Rectangle? _marqueeRect;
    private bool _marqueeActive;
    private Point _marqueeStart;
    private long _editModeEnteredMs;

    /// <summary>Session-only edit preview backdrop: null = transparent (live desktop), else an ARGB color.</summary>
    private Color? _previewBackdropColor;

    // ------------------------------------------------------------------
    // Edit-mode chrome
    // ------------------------------------------------------------------

    /// <summary>Builds the edit-only overlays once; they stay collapsed outside edit mode.</summary>
    private void EnsureEditChrome()
    {
        if (_editBanner is not null)
        {
            return;
        }

        _previewBackground = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        RootGrid.Children.Insert(0, _previewBackground);

        void AddEdge(bool vertical, bool negativeSide)
        {
            var gradient = new LinearGradientBrush
            {
                StartPoint = vertical
                    ? new Point(negativeSide ? 0 : 1, 0)
                    : new Point(0, negativeSide ? 0 : 1),
                EndPoint = vertical
                    ? new Point(negativeSide ? 1 : 0, 0)
                    : new Point(0, negativeSide ? 1 : 0),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x59, 0x00, 0x00, 0x00), 0),
                    new GradientStop(Colors.Transparent, 1),
                },
            };
            var edge = new Rectangle
            {
                Fill = gradient,
                Width = vertical ? VignetteThickness : double.NaN,
                Height = vertical ? double.NaN : VignetteThickness,
                HorizontalAlignment = vertical ? (negativeSide ? HorizontalAlignment.Left : HorizontalAlignment.Right) : HorizontalAlignment.Stretch,
                VerticalAlignment = vertical ? VerticalAlignment.Stretch : (negativeSide ? VerticalAlignment.Top : VerticalAlignment.Bottom),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            RootGrid.Children.Add(edge);
            Panel.SetZIndex(edge, 5);
            _vignetteEdges.Add(edge);
        }

        AddEdge(vertical: true, negativeSide: true);
        AddEdge(vertical: true, negativeSide: false);
        AddEdge(vertical: false, negativeSide: true);
        AddEdge(vertical: false, negativeSide: false);

        _editBanner = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x1B, 0x2A, 0x4A)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 6, 14, 6),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 10, 0, 0),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 12,
                Text = "编辑模式 · 拖拽移动 · 角柄缩放 · 方向键微调 · Ctrl+点击多选 · Del 删除 · Ctrl+D 复制 · Ctrl+Z 撤销 · Esc 退出",
            },
            Visibility = Visibility.Collapsed,
        };
        RootGrid.Children.Add(_editBanner);
        Panel.SetZIndex(_editBanner, 6);
        Panel.SetZIndex(EditPanel, 8);
        Panel.SetZIndex(RevealPanelButton, 8);

        _sizeLabel = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 11,
            Background = new SolidColorBrush(Color.FromArgb(0xB4, 0x22, 0x22, 0x33)),
            Padding = new Thickness(5, 2, 5, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        RootGrid.Children.Add(_sizeLabel);
        Panel.SetZIndex(_sizeLabel, 6);

        _marqueeRect = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0xFF, 0x44, 0xAA, 0xFF)),
            StrokeThickness = 1,
            Fill = new SolidColorBrush(Color.FromArgb(0x22, 0x44, 0xAA, 0xFF)),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        RootGrid.Children.Add(_marqueeRect);
        Panel.SetZIndex(_marqueeRect, 7);

        BuildAlignToolbar();
    }

    /// <summary>Shows or hides every edit-mode chrome piece.</summary>
    private void ApplyEditModeChrome(bool editMode)
    {
        EnsureEditChrome();
        _editBanner!.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;
        foreach (var edge in _vignetteEdges)
        {
            edge.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;
        }

        ApplyPreviewBackdrop();
        if (!editMode)
        {
            _sizeLabel!.Visibility = Visibility.Collapsed;
            _marqueeRect!.Visibility = Visibility.Collapsed;
            _alignToolbar!.Visibility = Visibility.Collapsed;
        }
        else
        {
            UpdateAlignToolbar();
        }
    }

    /// <summary>Applies the session preview backdrop (transparent / dark / light) behind the elements.</summary>
    private void ApplyPreviewBackdrop()
    {
        if (_previewBackground is null)
        {
            return;
        }

        _previewBackground.Background = _previewBackdropColor is { } color
            ? new SolidColorBrush(color)
            : null;
        _previewBackground.Visibility = _editMode && _previewBackdropColor is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void PreviewBackgroundCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || PreviewBackgroundCombo.SelectedIndex < 0)
        {
            return;
        }

        _previewBackdropColor = PreviewBackgroundCombo.SelectedIndex switch
        {
            1 => Color.FromRgb(0x20, 0x20, 0x20),
            2 => Color.FromRgb(0xE8, 0xE8, 0xE8),
            _ => null,
        };
        ApplyPreviewBackdrop();
    }

    // ------------------------------------------------------------------
    // Sample content (edit mode without live player data)
    // ------------------------------------------------------------------

    /// <summary>Playback position of the built-in sample track, looping for the whole edit session.</summary>
    private double SamplePosition()
        => (_clock.MonotonicMs - _editModeEnteredMs) / 1000.0 % SampleContent.DurationSeconds;

    /// <summary>
    /// Fills in sample content for elements that have nothing live to show (empty title
    /// lines, no output device), so nothing on the canvas is an invisible blank.
    /// </summary>
    private void ApplyEditModeSamples()
    {
        foreach (var visual in _titleArtistVisuals)
        {
            if (visual.TitleText.Text.Length == 0)
            {
                visual.TitleText.Text = SampleContent.Title;
                visual.ArtistText.Text = SampleContent.Artists;
            }
        }

        foreach (var visual in _volumeVisuals)
        {
            visual.SetSampleVolume(_volumeMonitor.Current is null ? SampleContent.Volume : null);
        }

        RefreshElementVisibility();
    }

    /// <summary>Drops every sample back out so live content rules again after edit mode ends.</summary>
    private void RestoreLiveContent()
    {
        foreach (var visual in _volumeVisuals)
        {
            visual.SetSampleVolume(null);
        }

        ApplyLyricsDocuments();
    }

    // ------------------------------------------------------------------
    // Multi-selection (marquee + ctrl+click)
    // ------------------------------------------------------------------

    private void Visual_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editMode || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        if (e.OriginalSource is not DependencyObject source || !TryFindVisual(source, out var visual))
        {
            return;
        }

        Select(visual, additive: true);
        e.Handled = true;
    }

    /// <summary>Walks up the visual/logical trees to find which overlay element the event source belongs to.</summary>
    private bool TryFindVisual(DependencyObject source, out OverlayVisual match)
    {
        while (source is not null)
        {
            foreach (var candidate in _visuals)
            {
                if (ReferenceEquals(source, candidate.Root))
                {
                    match = candidate;
                    return true;
                }
            }

            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }

        match = null!;
        return false;
    }

    private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editMode)
        {
            return;
        }

        BeginMarquee(e);
    }

    /// <summary>Starts a rubber-band selection on the empty canvas; a near-zero drag counts as a plain deselect click.</summary>
    private void BeginMarquee(MouseButtonEventArgs e)
    {
        EnsureEditChrome();
        _marqueeActive = true;
        _marqueeStart = e.GetPosition(OverlayCanvas);
        _marqueeRect!.Width = 0;
        _marqueeRect.Height = 0;
        _marqueeRect.Margin = new Thickness(_marqueeStart.X, _marqueeStart.Y, 0, 0);
        _marqueeRect.Visibility = Visibility.Visible;
        OverlayCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_marqueeActive)
        {
            return;
        }

        var current = e.GetPosition(OverlayCanvas);
        var left = Math.Min(_marqueeStart.X, current.X);
        var top = Math.Min(_marqueeStart.Y, current.Y);
        _marqueeRect!.Width = Math.Abs(current.X - _marqueeStart.X);
        _marqueeRect.Height = Math.Abs(current.Y - _marqueeStart.Y);
        _marqueeRect.Margin = new Thickness(left, top, 0, 0);
        ApplyMarqueeSelection();
    }

    private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_marqueeActive)
        {
            return;
        }

        _marqueeActive = false;
        OverlayCanvas.ReleaseMouseCapture();
        _marqueeRect!.Visibility = Visibility.Collapsed;
        var tinyClick = _marqueeRect.Width < MinMarqueeDrag && _marqueeRect.Height < MinMarqueeDrag;
        ApplyMarqueeSelection();
        if (tinyClick && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Select(null);
        }
    }

    /// <summary>Recomputes the selection from the marquee rect; ctrl extends the current selection instead of replacing it.</summary>
    private void ApplyMarqueeSelection()
    {
        var left = _marqueeRect!.Margin.Left;
        var top = _marqueeRect.Margin.Top;
        var marquee = new ElementBounds(left, top, _marqueeRect.Width, _marqueeRect.Height);
        var hits = _visuals
            .Where(visual => Intersects(visual.RenderedBounds, marquee))
            .ToList();

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            foreach (var visual in hits.Where(visual => !_multiSelection.Contains(visual)))
            {
                _multiSelection.Add(visual);
            }
        }
        else
        {
            _multiSelection.Clear();
            _multiSelection.AddRange(hits);
        }

        if (_selected is null || !_multiSelection.Contains(_selected))
        {
            _selected = _multiSelection.LastOrDefault();
        }

        ApplySelectionVisuals();
        SyncListSelection();
        SyncSelectedPanel();
        UpdateAlignToolbar();
    }

    private static bool Intersects(ElementBounds a, ElementBounds b)
        => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>Pushes the selection rectangles onto every visual (primary + multi get boxes).</summary>
    private void ApplySelectionVisuals()
    {
        foreach (var visual in _visuals)
        {
            visual.SetSelected(_editMode && (_multiSelection.Contains(visual) || visual == _selected));
        }
    }

    private void ClearMultiSelection()
    {
        _multiSelection.Clear();
        UpdateAlignToolbar();
    }

    // ------------------------------------------------------------------
    // Batch align / distribute toolbar
    // ------------------------------------------------------------------

    private void BuildAlignToolbar()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        void Add(string label, RoutedEventHandler handler)
        {
            var button = new Button { Content = label, Padding = new Thickness(8, 2, 8, 2) };
            button.Click += handler;
            panel.Children.Add(button);
        }

        Add("左对齐", (_, _) => ApplyBatchAlign(AlignMode.Left));
        Add("水平居中", (_, _) => ApplyBatchAlign(AlignMode.CenterHorizontal));
        Add("右对齐", (_, _) => ApplyBatchAlign(AlignMode.Right));
        Add("顶对齐", (_, _) => ApplyBatchAlign(AlignMode.Top));
        Add("垂直居中", (_, _) => ApplyBatchAlign(AlignMode.Middle));
        Add("底对齐", (_, _) => ApplyBatchAlign(AlignMode.Bottom));
        Add("横向分布", (_, _) => ApplyBatchDistribute(horizontal: true));
        Add("纵向分布", (_, _) => ApplyBatchDistribute(horizontal: false));

        _alignToolbar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x22, 0x22, 0x33)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 4, 8, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 14),
            Child = panel,
            Visibility = Visibility.Collapsed,
        };
        RootGrid.Children.Add(_alignToolbar);
        Panel.SetZIndex(_alignToolbar, 6);
    }

    /// <summary>The batch toolbar only means something with two or more selected elements.</summary>
    private void UpdateAlignToolbar()
    {
        if (_alignToolbar is null)
        {
            return;
        }

        _alignToolbar.Visibility = _editMode && _multiSelection.Count >= 2
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ApplyBatchAlign(AlignMode mode)
    {
        if (_multiSelection.Count < 2)
        {
            return;
        }

        PushUndoSnapshot("align");
        var bounds = _multiSelection.Select(visual => visual.RenderedBounds).ToArray();
        WriteBatchTargets(BatchLayout.Align(bounds, mode));
    }

    private void ApplyBatchDistribute(bool horizontal)
    {
        if (_multiSelection.Count < 3)
        {
            return;
        }

        PushUndoSnapshot("distribute");
        var bounds = _multiSelection.Select(visual => visual.RenderedBounds).ToArray();
        WriteBatchTargets(BatchLayout.Distribute(bounds, horizontal));
    }

    private void WriteBatchTargets((double Left, double Top)[] targets)
    {
        for (var i = 0; i < _multiSelection.Count; i++)
        {
            _multiSelection[i].MoveToRendered(targets[i].Left, targets[i].Top);
        }

        SaveConfig();
    }

    // ------------------------------------------------------------------
    // Keyboard commands
    // ------------------------------------------------------------------

    /// <summary>Handles the edit-mode keyboard commands; text fields keep their own keys.</summary>
    private void OnEditModeKey(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBoxBase or ComboBoxItem or ComboBox)
        {
            return;
        }

        var step = e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Shift) ? NudgeLargeStep : NudgeStep;
        var dx = e.Key switch
        {
            Key.Left => -step,
            Key.Right => step,
            _ => 0,
        };
        var dy = e.Key switch
        {
            Key.Up => -step,
            Key.Down => step,
            _ => 0,
        };

        if (dx != 0 || dy != 0)
        {
            NudgeSelection(dx, dy);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            DeleteSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.D && e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Control))
        {
            DuplicateSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.Z && e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Control))
        {
            UndoLastEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.A && e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Control))
        {
            SelectAllElements();
            e.Handled = true;
        }
    }

    private void NudgeSelection(double dx, double dy)
    {
        var targets = SelectionTargets().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        PushUndoSnapshot("nudge");
        foreach (var visual in targets)
        {
            visual.MoveBy(dx, dy);
        }

        SaveConfig();
    }

    private IEnumerable<OverlayVisual> SelectionTargets()
        => _multiSelection.Count > 0 ? _multiSelection : _selected is null ? [] : [_selected];

    // ------------------------------------------------------------------
    // Undo
    // ------------------------------------------------------------------

    /// <summary>Snapshots the current element list as the state to return to on the next undo.</summary>
    private void PushUndoSnapshot(string? coalesceKey = null)
        => _undoStack.Push(_config.Elements, coalesceKey);

    private void UndoLastEdit()
    {
        var snapshot = _undoStack.TryPop();
        if (snapshot is null)
        {
            return;
        }

        _config.Elements.Clear();
        _config.Elements.AddRange(snapshot);
        RebuildAllVisuals();
        SaveConfig();
    }

    private void OnVisualGestureStarted(object? sender, EventArgs e) => PushUndoSnapshot();

    private void OnVisualGestureEnded(object? sender, EventArgs e) => SyncCoordinateBox();

    /// <summary>Recreates every visual from the config; used by undo and layout import/reset.</summary>
    private void RebuildAllVisuals()
    {
        foreach (var visual in _visuals.ToArray())
        {
            UnregisterVisual(visual);
        }

        _visuals.Clear();
        foreach (var element in _config.Elements)
        {
            var visual = CreateVisual(element);
            if (visual is null)
            {
                continue;
            }

            RegisterVisual(visual);
            SeedVisualFromCurrentTrack(visual);
        }

        foreach (var visual in _visuals)
        {
            visual.SetEditMode(_editMode);
        }

        ApplyZOrder();
        ApplyLyricsDocuments();
        if (_editMode)
        {
            ApplyEditModeSamples();
        }
        else
        {
            RefreshElementVisibility();
        }

        RebuildElementList();
        Select(null);
    }

    // ------------------------------------------------------------------
    // Delete / duplicate
    // ------------------------------------------------------------------

    /// <summary>Deletes every selected element as one undoable step.</summary>
    private void DeleteSelection()
    {
        var targets = SelectionTargets().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        PushUndoSnapshot();
        foreach (var visual in targets)
        {
            DeleteElementCore(visual);
        }

        Select(null);
        RebuildElementList();
        RefreshElementVisibility();
        SaveConfig();
    }

    /// <summary>Removes an element's config and visual without side effects; callers handle undo, list and persistence.</summary>
    private void DeleteElementCore(OverlayVisual visual)
    {
        if (!_visuals.Remove(visual))
        {
            return;
        }

        UnregisterVisual(visual);
        _config.Elements.Remove(visual.Config);
    }

    /// <summary>Clones every selected element (fresh id, staggered position) as one undoable step.</summary>
    private void DuplicateSelection()
    {
        var targets = SelectionTargets().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        PushUndoSnapshot();
        OverlayVisual? firstCreated = null;
        foreach (var source in targets)
        {
            var clone = ElementFactory.CreateDuplicate(
                source.Config, _config.Elements.Select(element => element.Id), _currentBounds.Width, _currentBounds.Height);
            _config.Elements.Add(clone);
            var visual = CreateVisual(clone);
            if (visual is null)
            {
                _config.Elements.Remove(clone);
                continue;
            }

            RegisterVisual(visual);
            SeedVisualFromCurrentTrack(visual);
            firstCreated ??= visual;
        }

        ApplyZOrder();
        RebuildElementList();
        RefreshElementVisibility();
        Select(firstCreated);
        SaveConfig();
    }

    private void SelectAllElements()
    {
        if (!_editMode || _visuals.Count == 0)
        {
            return;
        }

        _multiSelection.Clear();
        _multiSelection.AddRange(_visuals);
        _selected = _visuals[^1];
        ApplySelectionVisuals();
        SyncListSelection();
        SyncSelectedPanel();
        UpdateAlignToolbar();
    }

    // ------------------------------------------------------------------
    // Layer z-order
    // ------------------------------------------------------------------

    /// <summary>Reindexes canvas z-order from the element list order: earlier = further back.</summary>
    private void ApplyZOrder()
    {
        for (var i = 0; i < _visuals.Count; i++)
        {
            Canvas.SetZIndex(_visuals[i].Root, i + 1);
        }
    }

    /// <summary>Applies a semantic layer move to both the visual list and the config list (they share one order).</summary>
    private void MoveLayer(OverlayVisual visual, LayerMove move)
    {
        var index = _visuals.IndexOf(visual);
        if (index < 0 || !LayerOrder.Move(_visuals, index, move))
        {
            return;
        }

        LayerOrder.Move(_config.Elements, index, move);
        ApplyZOrder();
        RebuildElementList();
        SyncListSelection();
        SaveConfig();
    }

    /// <summary>Reorders after a list drag-drop; takes the slot of the drop target item.</summary>
    private void MoveLayerTo(OverlayVisual visual, int targetItemIndex)
    {
        var fromIndex = _visuals.IndexOf(visual);
        if (fromIndex < 0)
        {
            return;
        }

        var targetIndex = Math.Clamp(targetItemIndex, 0, _visuals.Count - 1);
        if (!LayerOrder.MoveTo(_visuals, fromIndex, targetIndex)
            || !LayerOrder.MoveTo(_config.Elements, fromIndex, targetIndex))
        {
            return;
        }

        ApplyZOrder();
        SaveConfig();
    }

    // ------------------------------------------------------------------
    // Element context menu
    // ------------------------------------------------------------------

    /// <summary>Builds the right-click menu for one element: selection, edit, layer and preset commands.</summary>
    private ContextMenu BuildElementContextMenu(OverlayVisual visual)
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, RoutedEventHandler handler) 
        {
            var item = new MenuItem { Header = header };
            item.Click += handler;
            return item;
        }

        menu.Items.Add(Item("复制实例 (Ctrl+D)", (_, _) =>
        {
            Select(visual);
            DuplicateSelection();
        }));
        menu.Items.Add(Item("删除 (Del)", (_, _) =>
        {
            Select(visual);
            DeleteSelection();
        }));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("置为顶层", (_, _) => MoveLayer(visual, LayerMove.ToFront)));
        menu.Items.Add(Item("上移一层", (_, _) => MoveLayer(visual, LayerMove.Forward)));
        menu.Items.Add(Item("下移一层", (_, _) => MoveLayer(visual, LayerMove.Backward)));
        menu.Items.Add(Item("置为底层", (_, _) => MoveLayer(visual, LayerMove.ToBack)));

        menu.Items.Add(new Separator());
        var presets = new MenuItem { Header = "预设位置" };
        foreach (var (label, preset) in PresetLabels)
        {
            var captured = preset;
            presets.Items.Add(Item(label, (_, _) =>
            {
                Select(visual);
                CommitSelectedConfig(selected => selected.ApplyPresetPosition(captured));
            }));
        }

        menu.Items.Add(presets);
        return menu;
    }

    private static readonly (string Label, PresetPosition Preset)[] PresetLabels =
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

    // ------------------------------------------------------------------
    // Size label
    // ------------------------------------------------------------------

    /// <summary>Per-frame update of the selected element's live size annotation.</summary>
    private void UpdateSizeLabel()
    {
        if (_sizeLabel is null)
        {
            return;
        }

        if (!_editMode || _selected is null || _selected.Root.Visibility != Visibility.Visible)
        {
            if (_sizeLabel.Visibility != Visibility.Collapsed)
            {
                _sizeLabel.Visibility = Visibility.Collapsed;
                _lastSizeLabel = null;
            }

            return;
        }

        var bounds = _selected.RenderedBounds;
        var text = _selected.Config is TextElementConfig textConfig
            ? $"{bounds.Width:0} × {bounds.Height:0} · {textConfig.FontSize:0}px"
            : $"{bounds.Width:0} × {bounds.Height:0}";
        if (_lastSizeLabel != text)
        {
            _sizeLabel.Text = text;
            _lastSizeLabel = text;
        }

        var left = Math.Min(bounds.Right + 10, OverlayCanvas.ActualWidth - 120);
        var top = Math.Min(bounds.Bottom + 8, OverlayCanvas.ActualHeight - 30);
        _sizeLabel.Margin = new Thickness(Math.Max(4, left), Math.Max(4, top), 0, 0);
        _sizeLabel.Visibility = Visibility.Visible;
    }
}
