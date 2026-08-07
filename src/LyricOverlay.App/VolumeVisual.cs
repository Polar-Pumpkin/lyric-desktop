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

    public VolumeVisual(VolumeConfig config, Canvas canvas, Action onLayoutChanged, VolumeMonitor monitor)
        : base(config, canvas, onLayoutChanged)
    {
        _monitor = monitor;
    }

    public override string DisplayName => $"音量（{Config.Id}）";

    /// <summary>Whether a volume value is available; false hides the element (no output device).</summary>
    public override bool HasContent => _monitor.Current is not null;

    /// <summary>Frame hook: re-reads the gated volume and refreshes icon rows, percent and ratio.</summary>
    public void UpdateFrame()
    {
        var state = _monitor.Update();
        if (state is null)
        {
            Root.Visibility = Visibility.Collapsed;
            return;
        }

        Root.Visibility = Config.Visible ? Visibility.Visible : Visibility.Collapsed;
        var display = VolumeStatus.Calculate(state.Value);
        var plan = VolumeLayout.Plan(Config, display);
        var ratio = display.Ratio;

        if (Config.Style == RatioDisplayStyle.Ring)
        {
            SetVolumeRow(RingTopText, plan.TopRow, display.IconGlyph);
            SetVolumeRow(RingBottomText, plan.BottomRow, display.IconGlyph);
            SetVolumeRow(RingLeftText, plan.LeftRow, display.IconGlyph);
            SetVolumeRow(RingRightText, plan.RightRow, display.IconGlyph);
            SetVolumeRow(RingCenterText, plan.CenterRow, display.IconGlyph);
            RingFill.Data = BuildRingArc(ratio, Config.RingDiameter, Config.RingThickness);
        }
        else
        {
            SetVolumeRow(BarTopText, plan.PlainTextRow ?? plan.TopRow, display.IconGlyph);
            SetVolumeRow(BarBottomText, plan.BottomRow, display.IconGlyph);
            SetVolumeRow(BarLeftText, plan.LeftRow, display.IconGlyph);
            SetVolumeRow(BarRightText, plan.RightRow, display.IconGlyph);
            BarTrack.Visibility = plan.IsPlainText ? Visibility.Collapsed : Visibility.Visible;
            UpdateBarFillWidth(ratio);
        }
    }

    /// <summary>Volume visibility depends only on the device, not on the player state.</summary>
    public override void RefreshVisibility(bool ypmAvailable, bool hasTrack)
        => Root.Visibility = Config.Visible && HasContent ? Visibility.Visible : Visibility.Collapsed;

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        ApplyRatioDisplayConfig();
    }
}
