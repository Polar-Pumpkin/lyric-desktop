using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.YesPlayMusic;
using LyricOverlay.Core.YesPlayMusic.Mcp;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using CheckBox = System.Windows.Controls.CheckBox;
using TextBox = System.Windows.Controls.TextBox;

namespace LyricOverlay.App;

/// <summary>
/// Editor panel logic: the layer list (badges, rename, drag reorder), the per-type
/// property editors, tabs and collapsible sections, coordinate and value inputs, and the
/// global settings. Every mutation funnels through <see cref="CommitSelectedConfig"/>,
/// which snapshots undo state via the host, applies, re-renders, and persists.
/// </summary>
public partial class EditorWindow
{
    // ------------------------------------------------------------------
    // Layer list
    // ------------------------------------------------------------------

    private void SyncListSelection()
    {
        _loadingElementList = true;
        foreach (var itemObject in ElementListBox.Items)
        {
            var item = (ListBoxItem)itemObject;
            item.IsSelected = item.Tag == _host.Selected;
        }

        _loadingElementList = false;
    }

    private void ElementListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingElementList)
        {
            return;
        }

        _host.Select(((ListBoxItem?)ElementListBox.SelectedItem)?.Tag as OverlayVisual);
    }

    private void RebuildElementList()
    {
        _loadingElementList = true;
        ElementListBox.Items.Clear();
        foreach (var visual in _host.Visuals)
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
        var (glyph, color) = BadgeFor(visual.Config.Kind);
        var badge = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(6, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x55, color.R, color.G, color.B)),
            BorderBrush = new SolidColorBrush(color),
            BorderThickness = new Thickness(1),
            ToolTip = visual.Config.Kind.DisplayLabel(),
            Child = new TextBlock
            {
                Text = glyph.ToString(),
                FontSize = 11,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var label = new TextBlock
        {
            Text = visual.DisplayName,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        label.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                BeginListRename(visual);
                e.Handled = true;
            }
        };
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        stack.Children.Add(check);
        stack.Children.Add(badge);
        stack.Children.Add(label);
        return new ListBoxItem { Content = stack, Tag = visual };
    }

    /// <summary>Type badge glyph and accent color shown in the layer list.</summary>
    private static (char Glyph, Color Color) BadgeFor(ElementType type) => type switch
    {
        ElementType.Cover => ('封', Color.FromRgb(0x5B, 0x8D, 0xEF)),
        ElementType.TitleArtist => ('标', Color.FromRgb(0x9C, 0x6A, 0xDE)),
        ElementType.Progress => ('进', Color.FromRgb(0x4C, 0xAF, 0x7D)),
        ElementType.VerticalLyrics => ('词', Color.FromRgb(0xE0, 0xA6, 0x3F)),
        ElementType.KaraokeLine => ('卡', Color.FromRgb(0xE0, 0x6C, 0x9F)),
        ElementType.Volume => ('音', Color.FromRgb(0x6A, 0xC0, 0xC0)),
        ElementType.Spectrum => ('谱', Color.FromRgb(0x7F, 0xB3, 0xD4)),
        _ => ('？', Colors.Gray),
    };

    /// <summary>Swaps the list row's label for an edit box; Enter commits (undoable), Esc cancels.</summary>
    private void BeginListRename(OverlayVisual visual)
    {
        var index = _host.Visuals.IndexOf(visual);
        if (index < 0
            || ElementListBox.ItemContainerGenerator.ContainerFromIndex(index) is not ListBoxItem item
            || item.Content is not StackPanel row
            || row.Children.Count == 0
            || row.Children[^1] is not TextBlock)
        {
            return;
        }

        var box = new TextBox
        {
            Text = visual.Config.Name,
            FontSize = 12,
            Margin = new Thickness(6, 0, 0, 0),
            MinWidth = 130,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var finished = false;
        void Commit()
        {
            if (finished)
            {
                return;
            }

            finished = true;
            var name = box.Text.Trim();
            if (name != visual.Config.Name)
            {
                _host.PushUndoSnapshot("rename");
                visual.Config.Name = name;
                _host.SaveConfig();
            }

            RebuildElementList();
            NotifySelectionChanged();
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                finished = true;
                RebuildElementList();
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => Commit();
        row.Children[^1] = box;
        box.Focus();
        box.SelectAll();
    }

    private void ElementVisibility_Click(object sender, RoutedEventArgs e)
    {
        var check = (CheckBox)sender;
        if (check.Tag is not OverlayVisual visual)
        {
            return;
        }

        _host.PushUndoSnapshot("visible");
        visual.Config.Visible = check.IsChecked == true;
        if (_host.Selected == visual && !_loadingPanel)
        {
            VisibleCheck.IsChecked = visual.Config.Visible;
        }

        _host.RefreshElementVisibility();
        _host.SaveConfig();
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

    // ------------------------------------------------------------------
    // Layer list drag reorder
    // ------------------------------------------------------------------

    private OverlayVisual? _listDragVisual;
    private Point _listDragStart;
    private bool _listDragging;

    /// <summary>Attaches the drag-to-reorder gesture on the layer list.</summary>
    private void WireLayerList()
    {
        ElementListBox.PreviewMouseLeftButtonDown += ElementListBox_PreviewMouseLeftButtonDown;
        ElementListBox.PreviewMouseMove += ElementListBox_PreviewMouseMove;
        ElementListBox.PreviewMouseLeftButtonUp += ElementListBox_PreviewMouseLeftButtonUp;
    }

    private void ElementListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _listDragVisual = ListVisualUnderMouse(e);
        _listDragStart = e.GetPosition(ElementListBox);
        _listDragging = false;
    }

    private void ElementListBox_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_listDragVisual is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var position = e.GetPosition(ElementListBox);
        if (!_listDragging)
        {
            if (Math.Abs(position.X - _listDragStart.X) < 4 && Math.Abs(position.Y - _listDragStart.Y) < 4)
            {
                return;
            }

            _listDragging = true;
            ElementListBox.CaptureMouse();
        }

        ElementListBox.Cursor = Cursors.SizeNS;
    }

    private void ElementListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var wasDragging = _listDragging;
        var visual = _listDragVisual;
        _listDragVisual = null;
        if (_listDragging)
        {
            _listDragging = false;
            ElementListBox.ReleaseMouseCapture();
            ElementListBox.Cursor = null;
        }

        if (!wasDragging || visual is null)
        {
            return;
        }

        var target = ListIndexUnderMouse(e);
        if (target >= 0)
        {
            _host.MoveLayerTo(visual, target);
        }
    }

    private OverlayVisual? ListVisualUnderMouse(MouseEventArgs e)
    {
        var position = e.GetPosition(ElementListBox);
        for (var i = 0; i < ElementListBox.Items.Count; i++)
        {
            if (ElementListBox.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container)
            {
                continue;
            }

            var origin = container.TranslatePoint(new Point(0, 0), ElementListBox);
            if (new Rect(origin, container.RenderSize).Contains(position)
                && ElementListBox.Items[i] is ListBoxItem { Tag: OverlayVisual visual })
            {
                return visual;
            }
        }

        return null;
    }

    private int ListIndexUnderMouse(MouseEventArgs e)
    {
        var position = e.GetPosition(ElementListBox);
        var last = -1;
        for (var i = 0; i < ElementListBox.Items.Count; i++)
        {
            if (ElementListBox.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container)
            {
                continue;
            }

            var origin = container.TranslatePoint(new Point(0, 0), ElementListBox);
            last = i;
            if (position.Y < origin.Y + container.ActualHeight / 2)
            {
                return i;
            }
        }

        return last;
    }

    // ------------------------------------------------------------------
    // Add / delete
    // ------------------------------------------------------------------

    private void AddElement_Click(object sender, RoutedEventArgs e)
    {
        if (NewElementTypeCombo.SelectedIndex < 0)
        {
            return;
        }

        var type = ElementTypeRegistry.All[NewElementTypeCombo.SelectedIndex];
        var element = ElementFactory.CreateElement(
            type, _host.Config.Elements.Select(existing => existing.Id),
            _host.CurrentBounds.Width, _host.CurrentBounds.Height);
        if (element is null)
        {
            return;
        }

        _host.PushUndoSnapshot();
        _host.Config.Elements.Add(element);
        var visual = _host.CreateAndRegisterVisual(element);
        if (visual is null)
        {
            _host.Config.Elements.Remove(element);
            return;
        }

        NotifyListChanged();
        _host.Select(visual);
        _host.RefreshElementVisibility();
        _host.SaveConfig();
    }

    private void DeleteElement_Click(object sender, RoutedEventArgs e) => _host.DeleteSelection();

    // ------------------------------------------------------------------
    // Panel sync + commit pipeline
    // ------------------------------------------------------------------

    private void SyncPanel(OverlayVisual visual)
    {
        _loadingPanel = true;
        var config = visual.Config;
        var isLyrics = config is VerticalLyricsConfig;
        var isKaraoke = config is KaraokeLineConfig;
        var isCover = config is CoverConfig;
        var isProgress = config is ProgressConfig;
        var isTitleArtist = config is TitleArtistConfig;
        var isVolume = config is VolumeConfig;
        var isSpectrum = config is SpectrumConfig;
        AlignmentPanelSection.Visibility = isLyrics || isKaraoke || isTitleArtist ? Visibility.Visible : Visibility.Collapsed;
        LyricsPanelSection.Visibility = isLyrics ? Visibility.Visible : Visibility.Collapsed;
        KaraokePanelSection.Visibility = isKaraoke ? Visibility.Visible : Visibility.Collapsed;
        FontPanelSection.Visibility = config is TextElementConfig ? Visibility.Visible : Visibility.Collapsed;
        CoverPanelSection.Visibility = isCover ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelSection.Visibility = isProgress ? Visibility.Visible : Visibility.Collapsed;
        TitlePanelSection.Visibility = isTitleArtist ? Visibility.Visible : Visibility.Collapsed;
        VolumePanelSection.Visibility = isVolume ? Visibility.Visible : Visibility.Collapsed;
        SpectrumPanelSection.Visibility = isSpectrum ? Visibility.Visible : Visibility.Collapsed;

        OpacitySlider.Value = config.Opacity;
        VisibleCheck.IsChecked = config.Visible;
        DynamicsModeCombo.SelectedIndex = config.DynamicsMode switch
        {
            DynamicsMode.Off => 1,
            DynamicsMode.Custom => 2,
            _ => 0,
        };
        ApplyDynamicsModePanel(config.DynamicsMode);
        ElementDynamicsIntensitySlider.Value = config.DynamicsIntensity;
        ElementDynamicsIntensityValueText.Text = $"{config.DynamicsIntensity:0.00}";
        if (config is TextElementConfig text)
        {
            FontSizeSlider.Value = text.FontSize;
            FontFamilyCombo.Text = text.FontFamily;
            ChineseFontFamilyCombo.Text = text.ChineseFontFamily;
            FontWeightCombo.SelectedIndex = Math.Max(0, Array.IndexOf(FontWeightValues, text.FontWeight));
            ItalicCheck.IsChecked = text.FontStyle == "Italic";
            FontColorField.Text = text.FontColor;
        }

        if (config is AlignedTextElementConfig aligned)
        {
            AlignmentCombo.SelectedIndex = Math.Max(0, Array.IndexOf(AlignmentValues, aligned.Alignment));
        }

        if (config is VerticalLyricsConfig lyrics)
        {
            LyricsHeightSlider.Value = lyrics.Height > 0 ? lyrics.Height : VerticalLyricsConfig.DefaultViewportHeight;
            LyricsHeightValueText.Text = $"{LyricsHeightSlider.Value:0}";
            LineSpacingSlider.Value = lyrics.LineSpacing;
            MaxWidthSlider.Value = lyrics.MaxWidth;
            ShowTranslationCheck.IsChecked = lyrics.ShowTranslation;
            CurrentLineScaleSlider.Value = lyrics.CurrentLineScale;
        }
        else if (config is KaraokeLineConfig karaoke)
        {
            KaraokeTransitionCombo.SelectedIndex = Math.Max(0, Array.IndexOf(KaraokeTransitionValues, karaoke.KaraokeTransition));
            KaraokeSweepDirectionCombo.SelectedIndex = Math.Max(0, Array.IndexOf(KaraokeSweepDirectionValues, karaoke.KaraokeSweepDirection));
            KaraokeColorField.Text = karaoke.KaraokeColor;
            KaraokeRemainingColorField.Text = karaoke.KaraokeRemainingColor;
            KaraokeMaxWidthSlider.Value = karaoke.MaxWidth;
        }
        else if (config is TitleArtistConfig title)
        {
            TitleWidthSlider.Value = title.Width > 0 ? title.Width : TitleArtistConfig.DefaultTitleWidth;
            TitleWidthValueText.Text = $"{TitleWidthSlider.Value:0}";
            TitleLayoutCombo.SelectedIndex = Math.Max(0, Array.IndexOf(TitleLayoutValues, title.Layout));
        }
        else if (config is CoverConfig cover)
        {
            WidthSlider.Value = cover.Width > 0 ? cover.Width : CoverConfig.DefaultCoverSize;
            HeightSlider.Value = cover.Height > 0 ? cover.Height : CoverConfig.DefaultCoverSize;
        }
        else if (config is ProgressConfig progress)
        {
            ProgressStyleCombo.SelectedIndex = progress.Style switch
            {
                RatioDisplayStyle.Ring => 1,
                RatioDisplayStyle.None => 2,
                _ => 0,
            };
            ApplyProgressStylePanel(progress.Style);
            PopulateProgressPiecePanel(progress);
            BarWidthSlider.Value = progress.BarWidth;
            RingDiameterSlider.Value = progress.RingDiameter;
            RingThicknessSlider.Value = progress.RingThickness;
            TextSpacingSlider.Value = progress.TextSpacing;
            TextSpacingValueText.Text = $"{progress.TextSpacing:0}";
        }
        else if (config is VolumeConfig volume)
        {
            VolumeStyleCombo.SelectedIndex = volume.Style switch
            {
                RatioDisplayStyle.Ring => 1,
                RatioDisplayStyle.None => 2,
                _ => 0,
            };
            ApplyVolumeStylePanel(volume.Style);
            PopulateVolumePiecePanel(volume);
            VolumeBarWidthSlider.Value = volume.BarWidth;
            VolumeRingDiameterSlider.Value = volume.RingDiameter;
            VolumeRingThicknessSlider.Value = volume.RingThickness;
            VolumeTextSpacingSlider.Value = volume.TextSpacing;
            VolumeTextSpacingValueText.Text = $"{volume.TextSpacing:0}";
        }
        else if (config is SpectrumConfig spectrum)
        {
            SpectrumGrowthCombo.SelectedIndex = Math.Max(0, Array.IndexOf(SpectrumGrowthValues, spectrum.Growth));
            SpectrumMirrorCheck.IsChecked = spectrum.Mirror;
            SpectrumBarCountSlider.Value = spectrum.BarCount;
            SpectrumBarCountValueText.Text = $"{spectrum.BarCount:0}";
            SpectrumGapSlider.Value = spectrum.Gap;
            SpectrumGapValueText.Text = $"{spectrum.Gap:0}";
            SpectrumRadiusSlider.Value = spectrum.BarRadius;
            SpectrumRadiusValueText.Text = $"{spectrum.BarRadius:0}";
            SpectrumMinHeightSlider.Value = spectrum.MinBarHeight;
            SpectrumMinHeightValueText.Text = $"{spectrum.MinBarHeight:0}";
            SpectrumBaseColorField.Text = spectrum.BaseColor;
            SpectrumGradientCheck.IsChecked = spectrum.UseGradient;
            ApplySpectrumGradientPanel(spectrum.UseGradient);
            SpectrumGradientColorField.Text = spectrum.GradientColor;
            SpectrumSmoothingSlider.Value = spectrum.Smoothing;
            SpectrumSmoothingValueText.Text = $"{spectrum.Smoothing:0.00}";
            SpectrumSensitivitySlider.Value = spectrum.Sensitivity;
            SpectrumSensitivityValueText.Text = $"{spectrum.Sensitivity:0.00}";
            SpectrumFpsCombo.SelectedIndex = Math.Max(0, Array.IndexOf(SpectrumConfig.AllowedFps, spectrum.Fps));
        }

        SyncCoordinateBox();
        SyncSizePresetPanel();
        _loadingPanel = false;
    }

    /// <summary>Runs an edit-panel commit: snapshots undo state, applies the mutation to the
    /// selected element, re-applies the element, and persists. The optional coalesce key
    /// merges consecutive gestures on the same control (slider drags) into one undo step.
    /// Returns false when nothing is selected or the panel is loading.</summary>
    private bool CommitSelectedConfig(Action<OverlayVisual> apply, string? coalesceKey = null)
    {
        var selected = _host.Selected;
        if (_loadingPanel || selected is null)
        {
            return false;
        }

        _host.PushUndoSnapshot(coalesceKey is null ? null : $"{coalesceKey}:{selected.Config.Id}");
        apply(selected);
        selected.ApplyConfig();
        _host.SaveConfig();
        return true;
    }

    /// <summary>Typed variant: the mutation only runs when the selected element's config is a <typeparamref name="TConfig"/>.</summary>
    private bool CommitSelectedConfig<TConfig>(Action<TConfig> apply, string? coalesceKey = null)
        where TConfig : ElementConfig
    {
        var selected = _host.Selected;
        if (_loadingPanel || selected is null || selected.Config is not TConfig typed)
        {
            return false;
        }

        _host.PushUndoSnapshot(coalesceKey is null ? null : $"{coalesceKey}:{selected.Config.Id}");
        apply(typed);
        selected.ApplyConfig();
        _host.SaveConfig();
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
            _host.RefreshElementVisibility();
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.Opacity = OpacitySlider.Value;
            OpacityValueText.Text = $"{OpacitySlider.Value:0.00}";
        }, "opacity");

    // ------------------------------------------------------------------
    // Per-element audio dynamics (跟随全局 / 关 / 自定义)
    // ------------------------------------------------------------------

    private void DynamicsModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DynamicsModeCombo.SelectedItem is not ComboBoxItem { Tag: string tag }
            || !Enum.TryParse<DynamicsMode>(tag, out var mode))
        {
            return;
        }

        if (CommitSelectedConfig(selected => selected.Config.DynamicsMode = mode))
        {
            ApplyDynamicsModePanel(mode);
        }
    }

    private void ElementDynamicsIntensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig(selected =>
        {
            selected.Config.DynamicsIntensity = ElementDynamicsIntensitySlider.Value;
            ElementDynamicsIntensityValueText.Text = $"{ElementDynamicsIntensitySlider.Value:0.00}";
        }, "element-dynamics-intensity");

    /// <summary>Shows the custom-intensity row only for the 自定义 mode.</summary>
    private void ApplyDynamicsModePanel(DynamicsMode mode)
        => DynamicsCustomIntensityRow.Visibility = mode == DynamicsMode.Custom
            ? Visibility.Visible
            : Visibility.Collapsed;

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<TextElementConfig>(config =>
        {
            config.FontSize = FontSizeSlider.Value;
            FontSizeValueText.Text = $"{FontSizeSlider.Value:0}";
        }, "font-size");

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

        CommitSelectedConfig<TextElementConfig>(config => config.FontFamily = name);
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
        CommitSelectedConfig<TextElementConfig>(config => config.ChineseFontFamily = name);
    }

    private void FontWeightCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FontWeightCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = FontWeightValues[FontWeightCombo.SelectedIndex];
        CommitSelectedConfig<TextElementConfig>(config => config.FontWeight = value);
    }

    private void ItalicCheck_Checked(object sender, RoutedEventArgs e) => CommitItalic();

    private void ItalicCheck_Unchecked(object sender, RoutedEventArgs e) => CommitItalic();

    private void CommitItalic()
        => CommitSelectedConfig<TextElementConfig>(config =>
            config.FontStyle = ItalicCheck.IsChecked == true ? "Italic" : "Normal");

    private void PresetPositionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPanel || PresetPositionCombo.SelectedIndex < 0)
        {
            return;
        }

        var preset = MainWindow.PresetLabels[PresetPositionCombo.SelectedIndex].Preset;
        PresetPositionCombo.SelectedIndex = -1;
        CommitSelectedConfig(selected => selected.ApplyPresetPosition(preset), "preset");
    }

    private void SizePresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPanel || SizePresetCombo.SelectedItem is not ComboBoxItem { Tag: ElementSizePreset preset })
        {
            return;
        }

        SizePresetCombo.SelectedIndex = -1;
        if (CommitSelectedConfig(selected => selected.ApplySizePreset(preset), "size-preset"))
        {
            SyncCoordinateBox();
        }
    }

    /// <summary>Refills the size-preset combo with the presets the selected element
    /// supports (progress/volume support depends on the bar/ring style); the whole row
    /// hides for types with nothing to fill.</summary>
    private void SyncSizePresetPanel()
    {
        var presets = _host.Selected is null
            ? Array.Empty<ElementSizePreset>()
            : ElementSizePolicy.SupportedPresets(_host.Selected.Config);
        SizePresetRow.Visibility = presets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SizePresetCombo.Items.Clear();
        foreach (var preset in presets)
        {
            SizePresetCombo.Items.Add(new ComboBoxItem { Content = SizePresetLabel(preset), Tag = preset });
        }
    }

    private static string SizePresetLabel(ElementSizePreset preset) => preset switch
    {
        ElementSizePreset.FillHorizontal => "横向填充",
        ElementSizePreset.FillVertical => "纵向填充",
        _ => "铺满",
    };

    private void OnFontColorCommitted(object? sender, EventArgs e)
        => CommitSelectedConfig<TextElementConfig>(config => config.FontColor = FontColorField.Text, "font-color");

    private void OnKaraokeColorCommitted(object? sender, EventArgs e)
        => CommitSelectedConfig<KaraokeLineConfig>(config => config.KaraokeColor = KaraokeColorField.Text, "karaoke-color");

    private void OnKaraokeRemainingColorCommitted(object? sender, EventArgs e)
        => CommitSelectedConfig<KaraokeLineConfig>(
            config => config.KaraokeRemainingColor = KaraokeRemainingColorField.Text, "karaoke-remaining-color");

    private void KaraokeMaxWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitMaxWidthValue(KaraokeMaxWidthSlider, KaraokeMaxWidthValueText);

    private void KaraokeTransitionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (KaraokeTransitionCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = KaraokeTransitionValues[KaraokeTransitionCombo.SelectedIndex];
        CommitSelectedConfig<KaraokeLineConfig>(config => config.KaraokeTransition = value);
    }

    private void KaraokeSweepDirectionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (KaraokeSweepDirectionCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = KaraokeSweepDirectionValues[KaraokeSweepDirectionCombo.SelectedIndex];
        CommitSelectedConfig<KaraokeLineConfig>(config => config.KaraokeSweepDirection = value);
    }

    private void MaxWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitMaxWidthValue(MaxWidthSlider, MaxWidthValueText);

    /// <summary>Shared max-width commit for the vertical lyrics and karaoke sliders.</summary>
    private void CommitMaxWidthValue(Slider slider, TextBox valueText)
        => CommitSelectedConfig<LyricsElementConfig>(config =>
        {
            config.MaxWidth = slider.Value;
            valueText.Text = $"{slider.Value:0}";
        }, "max-width");

    private void LineSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VerticalLyricsConfig>(config =>
        {
            config.LineSpacing = LineSpacingSlider.Value;
            LineSpacingValueText.Text = $"{LineSpacingSlider.Value:0}";
        }, "line-spacing");

    private void LyricsHeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VerticalLyricsConfig>(config =>
        {
            config.Height = LyricsHeightSlider.Value;
            LyricsHeightValueText.Text = $"{LyricsHeightSlider.Value:0}";
        }, "lyrics-height");

    private void TitleWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<TitleArtistConfig>(config =>
        {
            config.Width = TitleWidthSlider.Value;
            TitleWidthValueText.Text = $"{TitleWidthSlider.Value:0}";
        }, "title-width");

    private void TitleLayoutCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TitleLayoutCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = TitleLayoutValues[TitleLayoutCombo.SelectedIndex];
        CommitSelectedConfig<TitleArtistConfig>(config => config.Layout = value);
    }

    private void AlignmentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AlignmentCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = AlignmentValues[AlignmentCombo.SelectedIndex];
        CommitSelectedConfig<AlignedTextElementConfig>(config => config.Alignment = value);
    }

    private void ShowTranslationCheck_Checked(object sender, RoutedEventArgs e) => CommitShowTranslation();

    private void ShowTranslationCheck_Unchecked(object sender, RoutedEventArgs e) => CommitShowTranslation();

    private void CommitShowTranslation()
        => CommitSelectedConfig<LyricsElementConfig>(config => config.ShowTranslation = ShowTranslationCheck.IsChecked == true);

    private void CurrentLineScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VerticalLyricsConfig>(config =>
        {
            config.CurrentLineScale = CurrentLineScaleSlider.Value;
            CurrentLineScaleValueText.Text = $"{CurrentLineScaleSlider.Value:0.00}";
        }, "line-scale");

    private void WidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<CoverConfig>(config =>
        {
            config.Width = WidthSlider.Value;
            WidthValueText.Text = $"{WidthSlider.Value:0}";
        }, "cover-width");

    private void HeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<CoverConfig>(config =>
        {
            config.Height = HeightSlider.Value;
            HeightValueText.Text = $"{HeightSlider.Value:0}";
        }, "cover-height");

    private void BarWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.BarWidth = BarWidthSlider.Value;
            BarWidthValueText.Text = $"{BarWidthSlider.Value:0}";
        }, "bar-width");

    private void TextSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.TextSpacing = TextSpacingSlider.Value;
            TextSpacingValueText.Text = $"{TextSpacingSlider.Value:0}";
        }, "text-spacing");

    private void ProgressStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProgressStyleCombo.SelectedItem is not ComboBoxItem { Tag: string tag }
            || !Enum.TryParse<RatioDisplayStyle>(tag, out var style))
        {
            return;
        }

        CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.Style = style;
            ApplyProgressStylePanel(style);
            PopulateProgressPiecePanel(config);
        });
    }

    /// <summary>Shows the bar or ring parameter group, matching the current style.</summary>
    private void ApplyProgressStylePanel(RatioDisplayStyle style)
    {
        ProgressBarGroup.Visibility = style is RatioDisplayStyle.Bar or RatioDisplayStyle.Wavy ? Visibility.Visible : Visibility.Collapsed;
        ProgressRingGroup.Visibility = style == RatioDisplayStyle.Ring ? Visibility.Visible : Visibility.Collapsed;
        SyncSizePresetPanel();
    }

    /// <summary>Syncs the four time-piece rows from the config; the center anchor is only
    /// offered by the ring style, so the anchor combos are repopulated per style.</summary>
    private void PopulateProgressPiecePanel(ProgressConfig progress)
    {
        var includeCenter = progress.Style == RatioDisplayStyle.Ring;
        ElapsedVisibleCheck.IsChecked = progress.ShowElapsedTime;
        PopulateAnchorCombo(ElapsedAnchorCombo, progress.ElapsedTimeAnchor, includeCenter);
        RemainingVisibleCheck.IsChecked = progress.ShowRemainingTime;
        PopulateAnchorCombo(RemainingAnchorCombo, progress.RemainingTimeAnchor, includeCenter);
        TotalVisibleCheck.IsChecked = progress.ShowTotalTime;
        PopulateAnchorCombo(TotalAnchorCombo, progress.TotalTimeAnchor, includeCenter);
        PercentVisibleCheck.IsChecked = progress.ShowPercent;
        PopulateAnchorCombo(PercentAnchorCombo, progress.PercentAnchor, includeCenter);
    }

    private static void PopulateAnchorCombo(ComboBox combo, PieceAnchor anchor, bool includeCenter)
    {
        combo.Items.Clear();
        var display = !includeCenter && anchor == PieceAnchor.Center ? PieceAnchor.Top : anchor;
        for (var i = 0; i < AnchorValues.Length; i++)
        {
            if (!includeCenter && AnchorValues[i] == PieceAnchor.Center)
            {
                continue;
            }

            combo.Items.Add(new ComboBoxItem { Content = AnchorLabels[i], Tag = AnchorValues[i] });
            if (AnchorValues[i] == display)
            {
                combo.SelectedIndex = combo.Items.Count - 1;
            }
        }
    }

    private void RingDiameterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.RingDiameter = RingDiameterSlider.Value;
            RingDiameterValueText.Text = $"{RingDiameterSlider.Value:0}";
        }, "ring-diameter");

    private void RingThicknessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.RingThickness = RingThicknessSlider.Value;
            RingThicknessValueText.Text = $"{RingThicknessSlider.Value:0}";
        }, "ring-thickness");

    private void VolumeStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VolumeStyleCombo.SelectedItem is not ComboBoxItem { Tag: string tag }
            || !Enum.TryParse<RatioDisplayStyle>(tag, out var style))
        {
            return;
        }

        CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.Style = style;
            ApplyVolumeStylePanel(style);
            PopulateVolumePiecePanel(config);
        });
    }

    /// <summary>Shows the bar or ring parameter group, matching the current style; none shows neither.</summary>
    private void ApplyVolumeStylePanel(RatioDisplayStyle style)
    {
        VolumeBarGroup.Visibility = style is RatioDisplayStyle.Bar or RatioDisplayStyle.Wavy ? Visibility.Visible : Visibility.Collapsed;
        VolumeRingGroup.Visibility = style == RatioDisplayStyle.Ring ? Visibility.Visible : Visibility.Collapsed;
        SyncSizePresetPanel();
    }

    /// <summary>Syncs the two volume piece rows from the config; the center anchor is only
    /// offered by the ring style, so the anchor combos are repopulated per style.</summary>
    private void PopulateVolumePiecePanel(VolumeConfig volume)
    {
        var includeCenter = volume.Style == RatioDisplayStyle.Ring;
        VolumeIconCheck.IsChecked = volume.ShowIcon;
        PopulateAnchorCombo(VolumeIconAnchorCombo, volume.IconAnchor, includeCenter);
        VolumePercentCheck.IsChecked = volume.ShowPercent;
        PopulateAnchorCombo(VolumePercentAnchorCombo, volume.PercentAnchor, includeCenter);
    }

    private void VolumeBarWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.BarWidth = VolumeBarWidthSlider.Value;
            VolumeBarWidthValueText.Text = $"{VolumeBarWidthSlider.Value:0}";
        }, "bar-width");

    private void VolumeTextSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.TextSpacing = VolumeTextSpacingSlider.Value;
            VolumeTextSpacingValueText.Text = $"{VolumeTextSpacingSlider.Value:0}";
        }, "text-spacing");

    private void VolumeRingDiameterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.RingDiameter = VolumeRingDiameterSlider.Value;
            VolumeRingDiameterValueText.Text = $"{VolumeRingDiameterSlider.Value:0}";
        }, "ring-diameter");

    private void VolumeRingThicknessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.RingThickness = VolumeRingThicknessSlider.Value;
            VolumeRingThicknessValueText.Text = $"{VolumeRingThicknessSlider.Value:0}";
        }, "ring-thickness");

    private void VolumeIconCheck_Checked(object sender, RoutedEventArgs e)
        => CommitVolumePieceVisibility(VolumeIconCheck, (config, visible) => config.ShowIcon = visible);

    private void VolumeIconCheck_Unchecked(object sender, RoutedEventArgs e)
        => CommitVolumePieceVisibility(VolumeIconCheck, (config, visible) => config.ShowIcon = visible);

    private void VolumePercentCheck_Checked(object sender, RoutedEventArgs e)
        => CommitVolumePieceVisibility(VolumePercentCheck, (config, visible) => config.ShowPercent = visible);

    private void VolumePercentCheck_Unchecked(object sender, RoutedEventArgs e)
        => CommitVolumePieceVisibility(VolumePercentCheck, (config, visible) => config.ShowPercent = visible);

    private void VolumeIconAnchorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => CommitVolumePieceAnchor(VolumeIconAnchorCombo, (config, anchor) => config.IconAnchor = anchor);

    private void VolumePercentAnchorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => CommitVolumePieceAnchor(VolumePercentAnchorCombo, (config, anchor) => config.PercentAnchor = anchor);

    private void CommitVolumePieceVisibility(CheckBox check, Action<VolumeConfig, bool> set)
        => CommitSelectedConfig<VolumeConfig>(config => set(config, check.IsChecked == true));

    private void CommitVolumePieceAnchor(ComboBox combo, Action<VolumeConfig, PieceAnchor> set)
    {
        if (combo.SelectedItem is ComboBoxItem { Tag: PieceAnchor anchor })
        {
            CommitSelectedConfig<VolumeConfig>(config => set(config, anchor));
        }
    }

    private void ElapsedVisibleCheck_Checked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(ElapsedVisibleCheck, (config, visible) => config.ShowElapsedTime = visible);

    private void ElapsedVisibleCheck_Unchecked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(ElapsedVisibleCheck, (config, visible) => config.ShowElapsedTime = visible);

    private void RemainingVisibleCheck_Checked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(RemainingVisibleCheck, (config, visible) => config.ShowRemainingTime = visible);

    private void RemainingVisibleCheck_Unchecked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(RemainingVisibleCheck, (config, visible) => config.ShowRemainingTime = visible);

    private void TotalVisibleCheck_Checked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(TotalVisibleCheck, (config, visible) => config.ShowTotalTime = visible);

    private void TotalVisibleCheck_Unchecked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(TotalVisibleCheck, (config, visible) => config.ShowTotalTime = visible);

    private void PercentVisibleCheck_Checked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(PercentVisibleCheck, (config, visible) => config.ShowPercent = visible);

    private void PercentVisibleCheck_Unchecked(object sender, RoutedEventArgs e)
        => CommitTimePieceVisibility(PercentVisibleCheck, (config, visible) => config.ShowPercent = visible);

    private void ElapsedAnchorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => CommitTimePieceAnchor(ElapsedAnchorCombo, (config, anchor) => config.ElapsedTimeAnchor = anchor);

    private void RemainingAnchorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => CommitTimePieceAnchor(RemainingAnchorCombo, (config, anchor) => config.RemainingTimeAnchor = anchor);

    private void TotalAnchorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => CommitTimePieceAnchor(TotalAnchorCombo, (config, anchor) => config.TotalTimeAnchor = anchor);

    private void PercentAnchorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => CommitTimePieceAnchor(PercentAnchorCombo, (config, anchor) => config.PercentAnchor = anchor);

    private void CommitTimePieceVisibility(CheckBox check, Action<ProgressConfig, bool> set)
        => CommitSelectedConfig<ProgressConfig>(config => set(config, check.IsChecked == true));

    private void CommitTimePieceAnchor(ComboBox combo, Action<ProgressConfig, PieceAnchor> set)
    {
        if (combo.SelectedItem is ComboBoxItem { Tag: PieceAnchor anchor })
        {
            CommitSelectedConfig<ProgressConfig>(config => set(config, anchor));
        }
    }

    // ------------------------------------------------------------------
    // Global settings
    // ------------------------------------------------------------------

    private void GlobalTranslationCheck_Checked(object sender, RoutedEventArgs e) => CommitGlobalTranslation();

    private void GlobalTranslationCheck_Unchecked(object sender, RoutedEventArgs e) => CommitGlobalTranslation();

    private void CommitGlobalTranslation()
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-translation");
        _host.Config.ShowTranslation = GlobalTranslationCheck.IsChecked == true;
        foreach (var visual in _host.Visuals.OfType<VerticalLyricsVisual>())
        {
            visual.GlobalShowTranslation = _host.Config.ShowTranslation;
        }

        foreach (var visual in _host.Visuals.OfType<KaraokeLineVisual>())
        {
            visual.GlobalShowTranslation = _host.Config.ShowTranslation;
        }

        _host.SaveConfig();
    }

    private void GlobalShadowCheck_Checked(object sender, RoutedEventArgs e) => CommitGlobalShadow();

    private void GlobalShadowCheck_Unchecked(object sender, RoutedEventArgs e) => CommitGlobalShadow();

    private void CommitGlobalShadow()
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-shadow");
        _host.Config.ShowElementShadow = GlobalShadowCheck.IsChecked == true;
        foreach (var visual in _host.Visuals)
        {
            visual.GlobalShowShadow = _host.Config.ShowElementShadow;
            visual.ApplyConfig();
        }

        _host.SaveConfig();
    }

    private void GlobalOutlineCheck_Checked(object sender, RoutedEventArgs e) => CommitGlobalOutline();

    private void GlobalOutlineCheck_Unchecked(object sender, RoutedEventArgs e) => CommitGlobalOutline();

    private void CommitGlobalOutline()
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-outline");
        _host.Config.ShowElementOutline = GlobalOutlineCheck.IsChecked == true;
        foreach (var visual in _host.Visuals)
        {
            _host.ApplyGlobalOutline(visual);
            visual.ApplyConfig();
        }

        _host.SaveConfig();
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
            GlobalOutlineColorField.Text = _host.Config.ElementOutlineColor;
            return;
        }

        _host.PushUndoSnapshot("global-outline-color");
        _host.Config.ElementOutlineColor = value!;
        foreach (var visual in _host.Visuals)
        {
            _host.ApplyGlobalOutline(visual);
            visual.ApplyConfig();
        }

        _host.SaveConfig();
    }

    private void GlobalOutlineThicknessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-outline-thickness");
        _host.Config.ElementOutlineThickness = GlobalOutlineThicknessSlider.Value;
        GlobalOutlineThicknessValueText.Text = $"{GlobalOutlineThicknessSlider.Value:0.0}";
        foreach (var visual in _host.Visuals)
        {
            _host.ApplyGlobalOutline(visual);
            visual.ApplyConfig();
        }

        _host.SaveConfig();
    }

    // ------------------------------------------------------------------
    // Global audio dynamics (音频动感)
    // ------------------------------------------------------------------

    private void DynamicsEnabledCheck_Checked(object sender, RoutedEventArgs e) => CommitDynamicsEnabled();

    private void DynamicsEnabledCheck_Unchecked(object sender, RoutedEventArgs e) => CommitDynamicsEnabled();

    private void CommitDynamicsEnabled()
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-dynamics-enabled");
        _host.Config.Dynamics.Enabled = DynamicsEnabledCheck.IsChecked == true;
        _host.SaveConfig();
    }

    private void DynamicsIntensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-dynamics-intensity");
        _host.Config.Dynamics.Intensity = DynamicsIntensitySlider.Value;
        DynamicsIntensityValueText.Text = $"{DynamicsIntensitySlider.Value:0.00}";
        _host.SaveConfig();
    }

    private void DynamicsBreathSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-dynamics-breath");
        _host.Config.Dynamics.BreathWeight = DynamicsBreathSlider.Value;
        DynamicsBreathValueText.Text = $"{DynamicsBreathSlider.Value:0.00}";
        _host.SaveConfig();
    }

    private void DynamicsPulseSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.PushUndoSnapshot("global-dynamics-pulse");
        _host.Config.Dynamics.PulseWeight = DynamicsPulseSlider.Value;
        DynamicsPulseValueText.Text = $"{DynamicsPulseSlider.Value:0.00}";
        _host.SaveConfig();
    }

    private void AutoStartCheck_Checked(object sender, RoutedEventArgs e) => CommitAutoStart();

    private void AutoStartCheck_Unchecked(object sender, RoutedEventArgs e) => CommitAutoStart();

    private void CommitAutoStart()
    {
        if (_loadingSettings)
        {
            return;
        }

        _host.SetAutoStart(AutoStartCheck.IsChecked == true);
    }

    private void PreviewBackgroundCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || PreviewBackgroundCombo.SelectedIndex < 0)
        {
            return;
        }

        _host.SetPreviewBackdrop(PreviewBackgroundCombo.SelectedIndex);
    }

    // ------------------------------------------------------------------
    // YesPlayMusic connection (legacy API vs 3.0 MCP)
    // ------------------------------------------------------------------

    private void PlayerModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || PlayerModeCombo.SelectedIndex < 0)
        {
            return;
        }

        var mode = PlayerModeCombo.SelectedIndex switch
        {
            1 => YesPlayMusicMode.Legacy,
            2 => YesPlayMusicMode.Mcp,
            _ => YesPlayMusicMode.Auto,
        };
        if (_host.Config.YesPlayMusicMode == mode)
        {
            return;
        }

        _host.PushUndoSnapshot("player-mode");
        _host.Config.YesPlayMusicMode = mode;
        _host.SaveConfig();
        PlayerConnectionStatus.Text = "";
    }

    private void McpPortBox_LostFocus(object sender, RoutedEventArgs e) => CommitMcpSettings();

    private void McpTokenBox_LostFocus(object sender, RoutedEventArgs e) => CommitMcpSettings();

    /// <summary>Commits the port/token boxes; false when the port is invalid (nothing saved).</summary>
    private bool CommitMcpSettings()
    {
        if (_loadingSettings)
        {
            return true;
        }

        if (!int.TryParse(McpPortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            PlayerConnectionStatus.Text = "MCP 端口必须是 1~65535 之间的数字";
            McpPortBox.Text = _host.Config.YesPlayMusicMcpPort.ToString();
            return false;
        }

        var token = McpTokenBox.Text.Trim();
        if (port == _host.Config.YesPlayMusicMcpPort && token == _host.Config.YesPlayMusicMcpToken)
        {
            return true;
        }

        _host.PushUndoSnapshot("mcp-settings");
        _host.Config.YesPlayMusicMcpPort = port;
        _host.Config.YesPlayMusicMcpToken = token;
        _host.SaveConfig();
        PlayerConnectionStatus.Text = "";
        return true;
    }

    private async void TestPlayerConnection_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitMcpSettings())
        {
            return;
        }

        TestPlayerConnectionButton.IsEnabled = false;
        PlayerConnectionStatus.Text = "正在检测…";
        try
        {
            var health = await _host.McpClient.ProbeHealthAsync(CancellationToken.None);
            if (health != McpHealth.Ok)
            {
                PlayerConnectionStatus.Text = health == McpHealth.NotYesPlayMusic
                    ? "该端口有服务响应，但不是 YesPlayMusic 的 MCP 服务"
                    : "端口未监听：请启动 YesPlayMusic 3.0，并在 设置 → MCP 开启本地服务";
                return;
            }

            var result = await _host.McpClient.CallToolAsync("get_now_playing", null, CancellationToken.None);
            PlayerConnectionStatus.Text = result.Outcome switch
            {
                McpToolOutcome.Success => "已连接：MCP 服务正常，可以读取播放状态",
                McpToolOutcome.Unauthorized => "服务要求访问令牌：请在 YesPlayMusic 设置 → MCP 复制令牌填入上方",
                McpToolOutcome.ToolError => $"已连接，但读取播放状态失败：{result.Error ?? "未知错误"}",
                _ => "连接中断：请确认 YesPlayMusic 正在运行后重试",
            };
        }
        finally
        {
            TestPlayerConnectionButton.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------
    // Tabs and collapsible sections
    // ------------------------------------------------------------------

    private void TabButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string tab })
        {
            ShowTab(tab);
        }
    }

    /// <summary>Switches the active tab; the toggle buttons behave as one exclusive group.</summary>
    private void ShowTab(string tab)
    {
        ElementsTabButton.IsChecked = tab == "elements";
        GlobalTabButton.IsChecked = tab == "global";
        LyricsTabButton.IsChecked = tab == "lyrics";
        ElementsTab.Visibility = tab == "elements" ? Visibility.Visible : Visibility.Collapsed;
        GlobalTab.Visibility = tab == "global" ? Visibility.Visible : Visibility.Collapsed;
        LyricsTab.Visibility = tab == "lyrics" ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Toggles a collapsible section via its "▾/▸ 标题" header.</summary>
    private void SectionHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBlock { Tag: string name } header && FindName(name) is UIElement panel)
        {
            var collapsing = panel.Visibility == Visibility.Visible;
            panel.Visibility = collapsing ? Visibility.Collapsed : Visibility.Visible;
            header.Text = (collapsing ? "▸ " : "▾ ") + header.Text[2..];
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------
    // Coordinate input
    // ------------------------------------------------------------------

    private void XCoordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitCoordinates();
            e.Handled = true;
        }
    }

    private void XCoordBox_LostFocus(object sender, RoutedEventArgs e) => CommitCoordinates();

    private void YCoordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitCoordinates();
            e.Handled = true;
        }
    }

    private void YCoordBox_LostFocus(object sender, RoutedEventArgs e) => CommitCoordinates();

    private void CommitCoordinates()
    {
        var selected = _host.Selected;
        if (_loadingPanel || selected is null)
        {
            return;
        }

        if (!double.TryParse(XCoordBox.Text, out var x) || !double.TryParse(YCoordBox.Text, out var y))
        {
            SyncCoordinateBox();
            return;
        }

        _host.PushUndoSnapshot("coords");
        selected.MoveToRendered(x, y);
        _host.SaveConfig();
    }

    /// <summary>Reflects the selected element's rendered top-left into the coordinate boxes.</summary>
    internal void SyncCoordinateBox()
    {
        if (_host.Selected is null)
        {
            XCoordBox.Text = "";
            YCoordBox.Text = "";
            return;
        }

        var bounds = _host.Selected.RenderedBounds;
        XCoordBox.Text = $"{bounds.Left:0}";
        YCoordBox.Text = $"{bounds.Top:0}";
    }

    // ------------------------------------------------------------------
    // Numeric value boxes (slider companions)
    // ------------------------------------------------------------------

    /// <summary>Wires every slider's value box so values are typeable; focus loss reverts to the slider value.</summary>
    private void AttachValueBoxSync()
    {
        AttachValueBox(OpacityValueText, OpacitySlider, "0.00");
        AttachValueBox(FontSizeValueText, FontSizeSlider, "0");
        AttachValueBox(WidthValueText, WidthSlider, "0");
        AttachValueBox(HeightValueText, HeightSlider, "0");
        AttachValueBox(BarWidthValueText, BarWidthSlider, "0");
        AttachValueBox(RingDiameterValueText, RingDiameterSlider, "0");
        AttachValueBox(RingThicknessValueText, RingThicknessSlider, "0");
        AttachValueBox(TextSpacingValueText, TextSpacingSlider, "0");
        AttachValueBox(VolumeBarWidthValueText, VolumeBarWidthSlider, "0");
        AttachValueBox(VolumeRingDiameterValueText, VolumeRingDiameterSlider, "0");
        AttachValueBox(VolumeRingThicknessValueText, VolumeRingThicknessSlider, "0");
        AttachValueBox(VolumeTextSpacingValueText, VolumeTextSpacingSlider, "0");
        AttachValueBox(LyricsHeightValueText, LyricsHeightSlider, "0");
        AttachValueBox(LineSpacingValueText, LineSpacingSlider, "0");
        AttachValueBox(MaxWidthValueText, MaxWidthSlider, "0");
        AttachValueBox(CurrentLineScaleValueText, CurrentLineScaleSlider, "0.00");
        AttachValueBox(KaraokeMaxWidthValueText, KaraokeMaxWidthSlider, "0");
        AttachValueBox(TitleWidthValueText, TitleWidthSlider, "0");
        AttachValueBox(SpectrumBarCountValueText, SpectrumBarCountSlider, "0");
        AttachValueBox(SpectrumGapValueText, SpectrumGapSlider, "0");
        AttachValueBox(SpectrumRadiusValueText, SpectrumRadiusSlider, "0");
        AttachValueBox(SpectrumMinHeightValueText, SpectrumMinHeightSlider, "0");
        AttachValueBox(SpectrumSmoothingValueText, SpectrumSmoothingSlider, "0.00");
        AttachValueBox(SpectrumSensitivityValueText, SpectrumSensitivitySlider, "0.00");
        AttachValueBox(GlobalOutlineThicknessValueText, GlobalOutlineThicknessSlider, "0.0");
        AttachValueBox(DynamicsIntensityValueText, DynamicsIntensitySlider, "0.00");
        AttachValueBox(DynamicsBreathValueText, DynamicsBreathSlider, "0.00");
        AttachValueBox(DynamicsPulseValueText, DynamicsPulseSlider, "0.00");
        AttachValueBox(ElementDynamicsIntensityValueText, ElementDynamicsIntensitySlider, "0.00");
    }

    private static void AttachValueBox(TextBox box, Slider slider, string format)
    {
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
            {
                return;
            }

            if (double.TryParse(box.Text, out var value))
            {
                slider.Value = Math.Clamp(value, slider.Minimum, slider.Maximum);
            }

            e.Handled = true;
        };
        box.LostFocus += (_, _) => box.Text = slider.Value.ToString(format);
    }

    /// <summary>Fills a font combo with every installed family, each item previewed in its own face; typing custom names still works.</summary>
    private static void PopulateFontCombo(ComboBox combo)
    {
        foreach (var family in System.Windows.Media.Fonts.SystemFontFamilies
                     .Select(f => f.Source)
                     .OrderBy(name => name, StringComparer.CurrentCulture))
        {
            combo.Items.Add(new ComboBoxItem { Content = family, FontFamily = new FontFamily(family) });
        }
    }

    private void ApplyManualLyrics_Click(object sender, RoutedEventArgs e)
        => ManualLyricsStatus.Text = _host.ApplyManualLyricsText(ManualLyricsBox.Text);

    // ------------------------------------------------------------------
    // Spectrum panel
    // ------------------------------------------------------------------

    private void SpectrumGrowthCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SpectrumGrowthCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = SpectrumGrowthValues[SpectrumGrowthCombo.SelectedIndex];
        CommitSelectedConfig<SpectrumConfig>(config => config.Growth = value);
    }

    private void SpectrumMirrorCheck_Checked(object sender, RoutedEventArgs e) => CommitSpectrumMirror();

    private void SpectrumMirrorCheck_Unchecked(object sender, RoutedEventArgs e) => CommitSpectrumMirror();

    private void CommitSpectrumMirror()
        => CommitSelectedConfig<SpectrumConfig>(config => config.Mirror = SpectrumMirrorCheck.IsChecked == true);

    private void SpectrumBarCountSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<SpectrumConfig>(config =>
        {
            config.BarCount = (int)SpectrumBarCountSlider.Value;
            SpectrumBarCountValueText.Text = $"{config.BarCount:0}";
        }, "spectrum-bar-count");

    private void SpectrumGapSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<SpectrumConfig>(config =>
        {
            config.Gap = SpectrumGapSlider.Value;
            SpectrumGapValueText.Text = $"{config.Gap:0}";
        }, "spectrum-gap");

    private void SpectrumRadiusSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<SpectrumConfig>(config =>
        {
            config.BarRadius = SpectrumRadiusSlider.Value;
            SpectrumRadiusValueText.Text = $"{config.BarRadius:0}";
        }, "spectrum-radius");

    private void SpectrumMinHeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<SpectrumConfig>(config =>
        {
            config.MinBarHeight = SpectrumMinHeightSlider.Value;
            SpectrumMinHeightValueText.Text = $"{config.MinBarHeight:0}";
        }, "spectrum-min-height");

    private void OnSpectrumBaseColorCommitted(object? sender, EventArgs e)
        => CommitSelectedConfig<SpectrumConfig>(config => config.BaseColor = SpectrumBaseColorField.Text, "spectrum-base-color");

    private void SpectrumGradientCheck_Checked(object sender, RoutedEventArgs e) => CommitSpectrumGradient();

    private void SpectrumGradientCheck_Unchecked(object sender, RoutedEventArgs e) => CommitSpectrumGradient();

    private void CommitSpectrumGradient()
    {
        if (CommitSelectedConfig<SpectrumConfig>(config => config.UseGradient = SpectrumGradientCheck.IsChecked == true))
        {
            ApplySpectrumGradientPanel(SpectrumGradientCheck.IsChecked == true);
        }
    }

    private void ApplySpectrumGradientPanel(bool enabled)
        => SpectrumGradientRow.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;

    private void OnSpectrumGradientColorCommitted(object? sender, EventArgs e)
        => CommitSelectedConfig<SpectrumConfig>(config => config.GradientColor = SpectrumGradientColorField.Text, "spectrum-gradient-color");

    private void SpectrumSmoothingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<SpectrumConfig>(config =>
        {
            config.Smoothing = SpectrumSmoothingSlider.Value;
            SpectrumSmoothingValueText.Text = $"{config.Smoothing:0.00}";
        }, "spectrum-smoothing");

    private void SpectrumSensitivitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<SpectrumConfig>(config =>
        {
            config.Sensitivity = SpectrumSensitivitySlider.Value;
            SpectrumSensitivityValueText.Text = $"{config.Sensitivity:0.00}";
        }, "spectrum-sensitivity");

    private void SpectrumFpsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SpectrumFpsCombo.SelectedIndex < 0)
        {
            return;
        }

        var fps = SpectrumConfig.AllowedFps[SpectrumFpsCombo.SelectedIndex];
        CommitSelectedConfig<SpectrumConfig>(config => config.Fps = fps);
    }

    private static readonly SpectrumGrowth[] SpectrumGrowthValues =
        { SpectrumGrowth.Up, SpectrumGrowth.Down, SpectrumGrowth.Left, SpectrumGrowth.Right };

    private static readonly ElementAlignment[] AlignmentValues =
        { ElementAlignment.Left, ElementAlignment.Center, ElementAlignment.Right };

    private static readonly TitleArtistLayout[] TitleLayoutValues =
        { TitleArtistLayout.TitleFirst, TitleArtistLayout.ArtistFirst };

    private static readonly string[] FontWeightValues = { "Normal", "Light", "SemiBold", "Bold" };

    private static readonly KaraokeTransition[] KaraokeTransitionValues =
        { KaraokeTransition.None, KaraokeTransition.Fade, KaraokeTransition.SlideUp, KaraokeTransition.SlideLeft };

    private static readonly KaraokeSweepDirection[] KaraokeSweepDirectionValues =
        { KaraokeSweepDirection.FollowAlignment, KaraokeSweepDirection.LeftToRight, KaraokeSweepDirection.RightToLeft, KaraokeSweepDirection.CenterOut };

    private static readonly PieceAnchor[] AnchorValues =
        { PieceAnchor.Top, PieceAnchor.Bottom, PieceAnchor.Left, PieceAnchor.Right, PieceAnchor.Center };

    private static readonly string[] AnchorLabels = { "上方", "下方", "左侧", "右侧", "中心" };
}
