using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App;

/// <summary>
/// Volume element: displays the system output volume (Windows default endpoint, per ADR 0001)
/// as a five-state icon (Segoe MDL2 Assets glyphs at the element's font size/color), a rounded
/// percent text and a bar/ring ratio display. The icon and percent pieces are planned by the
/// pure <see cref="VolumeLayout"/> planner; rows carrying the icon glyph mix the MDL2 font for
/// the glyph with the element font for the text. The frame hook refreshes the value through the
/// gated <see cref="VolumeMonitor"/>; with no default output device the element hides entirely
/// and reappears automatically once the device is back.
/// </summary>
public sealed class VolumeVisual : RatioDisplayVisualBase<VolumeConfig>
{
    private readonly VolumeMonitor _monitor;
    private VolumeState? _sampleState;

    /// <summary>The last display state the rows and fill were built from; the volume barely ever
    /// changes, so an unchanged read must not re-plan rows and rebuild the fill every frame.</summary>
    private VolumeDisplayState? _appliedDisplay;

    /// <summary>Volume-ratio change below this counts as the same picture (sub-half-pixel of fill).</summary>
    private const double VolumeRatioEpsilon = 0.0005;

    public VolumeVisual(VolumeConfig config, Canvas canvas, Action onLayoutChanged, VolumeMonitor monitor)
        : base(config, canvas, onLayoutChanged)
    {
        _monitor = monitor;
    }

    public override string DisplayName => DisplayNameOf("音量", Config);

    /// <summary>Whether a volume value is available; false hides the element (no output device).</summary>
    public override bool HasContent => _sampleState is not null || _monitor.Current is not null;

    /// <summary>
    /// Edit-mode sample shown when the machine has no default output device, so the
    /// element stays laid-out and configurable; null returns to live values.
    /// </summary>
    public void SetSampleVolume(VolumeState? state)
    {
        _sampleState = state;
        _appliedDisplay = null;
    }

    /// <summary>Frame hook: re-reads the gated volume and refreshes icon rows, percent and ratio.</summary>
    public void UpdateFrame()
    {
        var state = _sampleState ?? _monitor.Update();
        if (state is null)
        {
            if (!EditModeActive)
            {
                Root.Visibility = Visibility.Collapsed;
            }

            return;
        }

        Root.Visibility = Config.Visible || EditModeActive ? Visibility.Visible : Visibility.Collapsed;
        var display = VolumeStatus.Calculate(state.Value);
        if (_appliedDisplay is { } applied
            && applied.IconGlyph == display.IconGlyph
            && applied.PercentText == display.PercentText
            && Math.Abs(applied.Ratio - display.Ratio) < VolumeRatioEpsilon)
        {
            return;
        }

        _appliedDisplay = display;
        var plan = VolumeLayout.Plan(Config, display);

        if (Config.Style == RatioDisplayStyle.Ring)
        {
            SetVolumeRow(RingTopText, plan.TopRow, display.IconGlyph);
            SetVolumeRow(RingBottomText, plan.BottomRow, display.IconGlyph);
            SetVolumeRow(RingLeftText, plan.LeftRow, display.IconGlyph);
            SetVolumeRow(RingRightText, plan.RightRow, display.IconGlyph);
            SetVolumeRow(RingCenterText, plan.CenterRow, display.IconGlyph);
            UpdateRingFill(display.Ratio, Config.RingDiameter, Config.RingThickness);
        }
        else
        {
            SetVolumeRow(BarTopText, plan.PlainTextRow ?? plan.TopRow, display.IconGlyph);
            SetVolumeRow(BarBottomText, plan.BottomRow, display.IconGlyph);
            SetVolumeRow(BarLeftText, plan.LeftRow, display.IconGlyph);
            SetVolumeRow(BarRightText, plan.RightRow, display.IconGlyph);
            BarTrack.Visibility = plan.IsPlainText ? Visibility.Collapsed : Visibility.Visible;
            UpdateBarFillWidth(display.Ratio);
        }
    }

    /// <summary>Volume visibility depends only on the device, not on the player state; edit mode keeps it selectable via the shared ghost rules.</summary>
    public override void RefreshVisibility(bool ypmAvailable, bool hasTrack)
    {
        if (EditModeActive)
        {
            base.RefreshVisibility(ypmAvailable, hasTrack);
            return;
        }

        Root.Visibility = Config.Visible && HasContent ? Visibility.Visible : Visibility.Collapsed;
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        ApplyRatioDisplayConfig();
        // Layout-affecting config (style, pieces, anchors) changes what the rows should say
        // even when the volume itself is unchanged; force one refresh.
        _appliedDisplay = null;
    }
}
