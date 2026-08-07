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
        var type = visual.Config.Type;
        var isLyrics = type == ElementType.VerticalLyrics;
        var isKaraoke = type == ElementType.KaraokeLine;
        var isCover = type == ElementType.Cover;
        var isProgress = type == ElementType.Progress;
        var isTitleArtist = type == ElementType.TitleArtist;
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
            KaraokeSweepDirectionCombo.SelectedIndex = Math.Max(0, Array.IndexOf(KaraokeSweepDirectionValues, visual.Config.KaraokeSweepDirection));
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

    private void KaraokeSweepDirectionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (KaraokeSweepDirectionCombo.SelectedIndex < 0)
        {
            return;
        }

        var value = KaraokeSweepDirectionValues[KaraokeSweepDirectionCombo.SelectedIndex];
        CommitSelectedConfig(selected => selected.Config.KaraokeSweepDirection = value);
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

    private static readonly ElementAlignment[] AlignmentValues =
        { ElementAlignment.Left, ElementAlignment.Center, ElementAlignment.Right };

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
}
