using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.App;

/// <summary>
/// Edit-mode editor: a regular, movable and resizable window instead of a fixed sidebar,
/// so it never covers elements placed at the screen edge. Rows are fluid (labels fixed,
/// sliders and combos stretch with the window), so high-DPI scale factors get room by
/// simply enlarging the window. Owns the element list, property editors, global settings
/// and lyric management; canvas-side state and gestures stay in <see cref="MainWindow"/>,
/// reached through the <c>_host</c> reference.
/// </summary>
public partial class EditorWindow : Window
{
    private readonly MainWindow _host;
    private bool _loadingPanel;
    private bool _loadingElementList;
    private bool _loadingSettings;

    public EditorWindow(MainWindow host)
    {
        _host = host;
        InitializeComponent();
        Owner = host;
        NewElementTypeCombo.ItemsSource = ElementTypeRegistry.All.Select(type => type.DisplayLabel()).ToList();
        NewElementTypeCombo.SelectedIndex = 0;
        AttachValueBoxSync();
        WireLayerList();
        PopulateFontCombo(FontFamilyCombo);
        PopulateFontCombo(ChineseFontFamilyCombo);
        LoadGlobalSettings();
        PopulateDisplayCombo();
        RestoreBoundsFromConfig();
    }

    // ------------------------------------------------------------------
    // Host notifications
    // ------------------------------------------------------------------

    /// <summary>Syncs the panel to the host's current selection (canvas click, undo, menu…).</summary>
    internal void NotifySelectionChanged()
    {
        SyncListSelection();
        if (_host.Selected is null)
        {
            SelectedElementLabel.Text = _host.MultiSelection.Count > 1
                ? $"已选 {_host.MultiSelection.Count} 个元素（面板显示最后点击的元素）"
                : "未选中元素";
            return;
        }

        SelectedElementLabel.Text = _host.Selected.DisplayName;
        SyncPanel(_host.Selected);
    }

    /// <summary>Rebuilds the element list after layer reorder, add/delete, undo or import.</summary>
    internal void NotifyListChanged()
    {
        RebuildElementList();
        SyncListSelection();
    }

    /// <summary>Shows the current track in the lyric-management tab.</summary>
    internal void SetCurrentTrack(PlayerPoll? poll)
        => ManualTrackLabel.Text = poll?.TrackId is null ? "当前曲目：无" : $"当前曲目：{poll.Title}";

    /// <summary>Called on edit-mode enter/exit; keeps the editor chrome in step.</summary>
    internal void SetEditModeState(bool active)
    {
        if (active)
        {
            // The editor window is constructed fresh for each edit session (a closed
            // window is not reused), and nothing populates the layer list until a
            // mutation fires NotifyListChanged — so rebuild it on entry.
            RebuildElementList();
            PopulateDisplayCombo();
        }
    }

    // ------------------------------------------------------------------
    // Window lifecycle
    // ------------------------------------------------------------------

    private void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _host.SetEditMode(false);
            e.Handled = true;
        }
        else if (e.Key == Key.Z && e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _host.UndoLastEdit();
            e.Handled = true;
        }
    }

    private void OnEditorClosing(object? sender, CancelEventArgs e)
    {
        SaveBoundsToConfig();
        _host.SaveConfig();
    }

    private void OnEditorClosed(object? sender, EventArgs e)
        => _host.NotifyEditorClosed();

    /// <summary>Restores the saved window bounds, clamped into the virtual desktop.</summary>
    private void RestoreBoundsFromConfig()
    {
        var config = _host.Config;
        if (!config.EditorWindowBoundsSaved
            || config.EditorWindowWidth < MinWidth
            || config.EditorWindowHeight < MinHeight)
        {
            return;
        }

        var left = Math.Clamp(config.EditorWindowLeft, SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - MinWidth);
        var top = Math.Clamp(config.EditorWindowTop, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - MinHeight);
        var width = Math.Min(config.EditorWindowWidth, SystemParameters.VirtualScreenWidth);
        var height = Math.Min(config.EditorWindowHeight, SystemParameters.VirtualScreenHeight);
        WindowState = WindowState.Normal;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    internal void SaveBoundsToConfig()
    {
        if (WindowState != WindowState.Normal || !IsLoaded)
        {
            return;
        }

        var config = _host.Config;
        config.EditorWindowBoundsSaved = true;
        config.EditorWindowLeft = Left;
        config.EditorWindowTop = Top;
        config.EditorWindowWidth = Width;
        config.EditorWindowHeight = Height;
    }

    // ------------------------------------------------------------------
    // Display selection
    // ------------------------------------------------------------------

    /// <summary>Rebuilds the target-display combo from the host's current screens.</summary>
    internal void PopulateDisplayCombo()
    {
        _loadingSettings = true;
        DisplayCombo.Items.Clear();
        var screens = _host.Screens;
        var saved = _host.Config.TargetDisplayDeviceName;
        var selectedIndex = 0;
        var matched = false;
        for (var i = 0; i < screens.Length; i++)
        {
            var screen = screens[i];
            DisplayCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{screen.DeviceName} ({screen.Bounds.Width:0}×{screen.Bounds.Height:0})",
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
            var currentIndex = Array.FindIndex(screens, screen => screen.DeviceName == _host.CurrentDeviceName);
            if (currentIndex < 0)
            {
                currentIndex = Array.FindIndex(screens, screen => screen.IsPrimary);
            }

            if (currentIndex >= 0)
            {
                selectedIndex = currentIndex;
            }
        }

        DisplayCombo.SelectedIndex = screens.Length > 0 ? selectedIndex : -1;
        _loadingSettings = false;
    }

    private void DisplayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || DisplayCombo.SelectedIndex < 0)
        {
            return;
        }

        var screen = _host.Screens[DisplayCombo.SelectedIndex];
        if (screen.DeviceName != _host.Config.TargetDisplayDeviceName)
        {
            _host.Config.TargetDisplayDeviceName = screen.DeviceName;
        }

        _host.ApplyDisplay(screen);
    }

    // ------------------------------------------------------------------
    // Global settings (synced once at construction, then event-driven)
    // ------------------------------------------------------------------

    private void LoadGlobalSettings()
    {
        var config = _host.Config;
        _loadingSettings = true;
        GlobalTranslationCheck.IsChecked = config.ShowTranslation;
        GlobalShadowCheck.IsChecked = config.ShowElementShadow;
        GlobalOutlineCheck.IsChecked = config.ShowElementOutline;
        GlobalOutlineColorField.Text = config.ElementOutlineColor;
        GlobalOutlineThicknessSlider.Value = config.ElementOutlineThickness;
        DynamicsEnabledCheck.IsChecked = config.Dynamics.Enabled;
        DynamicsIntensitySlider.Value = config.Dynamics.Intensity;
        DynamicsBreathSlider.Value = config.Dynamics.BreathWeight;
        DynamicsPulseSlider.Value = config.Dynamics.PulseWeight;
        AutoStartCheck.IsChecked = config.AutoStart;
        PlayerModeCombo.SelectedIndex = (int)config.YesPlayMusicMode;
        McpPortBox.Text = config.YesPlayMusicMcpPort.ToString();
        McpTokenBox.Text = config.YesPlayMusicMcpToken;
        PlayerConnectionStatus.Text = "";
        _loadingSettings = false;
    }
}
