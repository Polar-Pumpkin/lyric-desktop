using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using CheckBox = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace LyricOverlay.App;

/// <summary>
/// Edit-mode side panel: element instance list and the per-type property editors.
/// Pure UI — every change funnels through <see cref="CommitSelectedConfig"/>, which
/// applies the mutation, re-applies the element, and persists.
/// </summary>
public partial class MainWindow
{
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

        var type = ElementTypeRegistry.All[NewElementTypeCombo.SelectedIndex];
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
        SelectedElementLabel.Text = visual.DisplayName;
        AlignmentPanelSection.Visibility = isLyrics || isKaraoke || isTitleArtist ? Visibility.Visible : Visibility.Collapsed;
        LyricsPanelSection.Visibility = isLyrics ? Visibility.Visible : Visibility.Collapsed;
        KaraokePanelSection.Visibility = isKaraoke ? Visibility.Visible : Visibility.Collapsed;
        FontPanelSection.Visibility = config is TextElementConfig ? Visibility.Visible : Visibility.Collapsed;
        CoverPanelSection.Visibility = isCover ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelSection.Visibility = isProgress ? Visibility.Visible : Visibility.Collapsed;
        TitlePanelSection.Visibility = isTitleArtist ? Visibility.Visible : Visibility.Collapsed;
        VolumePanelSection.Visibility = isVolume ? Visibility.Visible : Visibility.Collapsed;

        OpacitySlider.Value = config.Opacity;
        VisibleCheck.IsChecked = config.Visible;
        if (config is TextElementConfig text)
        {
            FontSizeSlider.Value = text.FontSize;
            FontFamilyCombo.Text = text.FontFamily;
            ChineseFontFamilyCombo.Text = text.ChineseFontFamily;
            FontWeightCombo.SelectedIndex = Math.Max(0, Array.IndexOf(FontWeightValues, text.FontWeight));
            ItalicCheck.IsChecked = text.FontStyle == "Italic";
            FontColorBox.Text = text.FontColor;
            UpdateColorSwatch(FontColorSwatch, text.FontColor);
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
            KaraokeColorBox.Text = karaoke.KaraokeColor;
            UpdateColorSwatch(KaraokeColorSwatch, karaoke.KaraokeColor);
            KaraokeRemainingColorBox.Text = karaoke.KaraokeRemainingColor;
            UpdateColorSwatch(KaraokeRemainingColorSwatch, karaoke.KaraokeRemainingColor);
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

    /// <summary>Typed variant: the mutation only runs when the selected element's config is a <typeparamref name="TConfig"/>.</summary>
    private bool CommitSelectedConfig<TConfig>(Action<TConfig> apply) where TConfig : ElementConfig
    {
        var selected = _selected;
        if (_loadingPanel || selected is null || selected.Config is not TConfig typed)
        {
            return false;
        }

        apply(typed);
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
        => CommitSelectedConfig<TextElementConfig>(config =>
        {
            config.FontSize = FontSizeSlider.Value;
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
            if (_selected?.Config is TextElementConfig text)
            {
                FontColorBox.Text = text.FontColor;
            }

            return;
        }

        var color = value!;
        CommitSelectedConfig<TextElementConfig>(config =>
        {
            config.FontColor = color;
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
        => CommitColorBox<KaraokeLineConfig>(KaraokeColorBox, KaraokeColorSwatch,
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
        => CommitColorBox<KaraokeLineConfig>(KaraokeRemainingColorBox, KaraokeRemainingColorSwatch,
            config => config.KaraokeRemainingColor, (config, color) => config.KaraokeRemainingColor = color);

    /// <summary>
    /// Shared color-box commit: parses the box text, reverts to the current value when
    /// invalid, otherwise commits the color to the element config and updates its swatch.
    /// </summary>
    private void CommitColorBox<TConfig>(
        TextBox box, Border swatch,
        Func<TConfig, string> get, Action<TConfig, string> set) where TConfig : ElementConfig
    {
        var value = box.Text?.Trim();
        if (!OverlayVisual.TryParseColor(value, out _))
        {
            if (_selected?.Config is TConfig config)
            {
                box.Text = get(config);
            }

            return;
        }

        var color = value!;
        CommitSelectedConfig<TConfig>(config =>
        {
            set(config, color);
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
    private void CommitMaxWidthValue(Slider slider, TextBlock valueText)
        => CommitSelectedConfig<LyricsElementConfig>(config =>
        {
            config.MaxWidth = slider.Value;
            valueText.Text = $"{slider.Value:0}";
        });

    private void LineSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VerticalLyricsConfig>(config =>
        {
            config.LineSpacing = LineSpacingSlider.Value;
            LineSpacingValueText.Text = $"{LineSpacingSlider.Value:0}";
        });

    private void LyricsHeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VerticalLyricsConfig>(config =>
        {
            config.Height = LyricsHeightSlider.Value;
            LyricsHeightValueText.Text = $"{LyricsHeightSlider.Value:0}";
        });

    private void TitleWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<TitleArtistConfig>(config =>
        {
            config.Width = TitleWidthSlider.Value;
            TitleWidthValueText.Text = $"{TitleWidthSlider.Value:0}";
        });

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
        });

    private void WidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<CoverConfig>(config =>
        {
            config.Width = WidthSlider.Value;
            WidthValueText.Text = $"{WidthSlider.Value:0}";
        });

    private void HeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<CoverConfig>(config =>
        {
            config.Height = HeightSlider.Value;
            HeightValueText.Text = $"{HeightSlider.Value:0}";
        });

    private void BarWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.BarWidth = BarWidthSlider.Value;
            BarWidthValueText.Text = $"{BarWidthSlider.Value:0}";
        });

    private void TextSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.TextSpacing = TextSpacingSlider.Value;
            TextSpacingValueText.Text = $"{TextSpacingSlider.Value:0}";
        });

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
        });

    private void RingThicknessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<ProgressConfig>(config =>
        {
            config.RingThickness = RingThicknessSlider.Value;
            RingThicknessValueText.Text = $"{RingThicknessSlider.Value:0}";
        });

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
        });

    private void VolumeTextSpacingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.TextSpacing = VolumeTextSpacingSlider.Value;
            VolumeTextSpacingValueText.Text = $"{VolumeTextSpacingSlider.Value:0}";
        });

    private void VolumeRingDiameterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.RingDiameter = VolumeRingDiameterSlider.Value;
            VolumeRingDiameterValueText.Text = $"{VolumeRingDiameterSlider.Value:0}";
        });

    private void VolumeRingThicknessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => CommitSelectedConfig<VolumeConfig>(config =>
        {
            config.RingThickness = VolumeRingThicknessSlider.Value;
            VolumeRingThicknessValueText.Text = $"{VolumeRingThicknessSlider.Value:0}";
        });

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

    private static readonly ElementAlignment[] AlignmentValues =
        { ElementAlignment.Left, ElementAlignment.Center, ElementAlignment.Right };

    private static readonly TitleArtistLayout[] TitleLayoutValues =
        { TitleArtistLayout.TitleFirst, TitleArtistLayout.ArtistFirst };

    private static readonly string[] FontWeightValues = { "Normal", "Light", "SemiBold", "Bold" };

    private static readonly KaraokeTransition[] KaraokeTransitionValues =
        { KaraokeTransition.None, KaraokeTransition.Fade, KaraokeTransition.SlideUp, KaraokeTransition.SlideLeft };

    private static readonly KaraokeSweepDirection[] KaraokeSweepDirectionValues =
        { KaraokeSweepDirection.FollowAlignment, KaraokeSweepDirection.LeftToRight, KaraokeSweepDirection.RightToLeft, KaraokeSweepDirection.CenterOut };

    private static readonly PresetPosition[] PresetPositions =
    {
        PresetPosition.TopLeft, PresetPosition.TopCenter, PresetPosition.TopRight,
        PresetPosition.MiddleLeft, PresetPosition.Center, PresetPosition.MiddleRight,
        PresetPosition.BottomLeft, PresetPosition.BottomCenter, PresetPosition.BottomRight,
    };

    private static readonly PieceAnchor[] AnchorValues =
        { PieceAnchor.Top, PieceAnchor.Bottom, PieceAnchor.Left, PieceAnchor.Right, PieceAnchor.Center };

    private static readonly string[] AnchorLabels = { "上方", "下方", "左侧", "右侧", "中心" };
}
