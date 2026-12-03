using System.Text.Json.Nodes;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Interaction;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Visibility;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.Core.Tests.V3;

public class InteractionTests
{
    // ---- InteractionPolicy truth table ----

    [Theory]
    // editing, fullscreenHidden, passThrough, mode, modifierDown, over, expected
    [InlineData(false, false, false, ClickMode.Hover, false, true, true)]
    [InlineData(false, false, false, ClickMode.Hover, true, true, true)]
    [InlineData(false, false, false, ClickMode.Hover, false, false, false)]
    [InlineData(false, false, false, ClickMode.Modifier, false, true, false)]
    [InlineData(false, false, false, ClickMode.Modifier, true, true, true)]
    [InlineData(false, false, false, ClickMode.Modifier, true, false, false)]
    [InlineData(true, false, false, ClickMode.Hover, false, true, false)]
    [InlineData(false, true, false, ClickMode.Hover, false, true, false)]
    [InlineData(false, false, true, ClickMode.Hover, false, true, false)]
    [InlineData(false, false, true, ClickMode.Modifier, true, true, false)]
    public void Policy_Decide(bool editing, bool hidden, bool passThrough, ClickMode mode, bool modifierDown, bool over, bool expected)
    {
        Assert.Equal(expected, InteractionPolicy.Decide(editing, hidden, passThrough, mode, modifierDown, over));
    }

    // ---- InteractionHitTester ----

    [Fact]
    public void HitTester_ReturnsTopmostContainingElement()
    {
        LayoutRect[] bounds = [new(0, 0, 100, 100), new(50, 50, 100, 100)];

        Assert.Equal(1, InteractionHitTester.Hit(bounds, 60, 60));
        Assert.Equal(0, InteractionHitTester.Hit(bounds, 10, 10));
        Assert.Equal(-1, InteractionHitTester.Hit(bounds, 300, 300));
    }

    [Fact]
    public void HitTester_RightAndBottomEdgesAreExclusive()
    {
        LayoutRect[] bounds = [new(10, 10, 20, 20)];

        Assert.Equal(0, InteractionHitTester.Hit(bounds, 10, 10));
        Assert.Equal(-1, InteractionHitTester.Hit(bounds, 30, 15));
        Assert.Equal(-1, InteractionHitTester.Hit(bounds, 15, 30));
    }

    [Fact]
    public void HitTester_SkipsEmptyRects()
    {
        LayoutRect[] bounds = [new(0, 0, 100, 100), default, new(0, 0, 0, 50)];

        Assert.Equal(0, InteractionHitTester.Hit(bounds, 0, 0));
        Assert.Equal(-1, InteractionHitTester.Hit([], 0, 0));
    }

    [Fact]
    public void HitTester_WorksOnPlacedFrames()
    {
        // Anchor + offset + scale come from LayoutScale.Place; the hit tester sees the placed rect.
        var element = ElementCatalog.Create(ElementType.Volume, []);
        element.Frame.Width = 200;
        var rect = LayoutScale.Place(element.Frame, 200 * 1.5, 40 * 1.5, 1920, 1080);

        Assert.Equal(0, InteractionHitTester.Hit([rect], rect.Left + 1, rect.Top + 1));
        Assert.Equal(-1, InteractionHitTester.Hit([rect], rect.Left - 1, rect.Top + 1));
    }

    // ---- VolumeStep ----

    [Theory]
    [InlineData(0.5, 120, 0.02, 0.52)]
    [InlineData(0.5, -120, 0.02, 0.48)]
    [InlineData(0.5, 240, 0.05, 0.6)]
    [InlineData(0.99, 120, 0.02, 1.0)]
    [InlineData(0.01, -120, 0.02, 0.0)]
    [InlineData(0.5, 60, 0.02, 0.51)]
    public void VolumeStep_AppliesAndClamps(double level, int delta, double step, double expected)
    {
        Assert.Equal(expected, VolumeStep.Apply(level, delta, step)!.Value, 4);
    }

    [Theory]
    [InlineData(0.5, 120, 0)]
    [InlineData(0.5, 0, 0.02)]
    [InlineData(double.NaN, 120, 0.02)]
    public void VolumeStep_NoOp_ReturnsNull(double level, int delta, double step)
    {
        Assert.Null(VolumeStep.Apply(level, delta, step));
    }

    // ---- InteractionTargets ----

    [Fact]
    public void Targets_VolumeIsInteractiveByDefault_OthersNot()
    {
        Assert.True(InteractionTargets.IsInteractive(ElementCatalog.Create(ElementType.Volume, [])));
        Assert.False(InteractionTargets.IsInteractive(ElementCatalog.Create(ElementType.Lyrics, [])));
        Assert.False(InteractionTargets.IsInteractive(ElementCatalog.Create(ElementType.Clock, [])));
    }

    [Fact]
    public void Targets_VolumeWithBothFeaturesOff_OrHidden_IsNotInteractive()
    {
        var off = ElementCatalog.Create(ElementType.Volume, []);
        var props = (VolumeProps)off.Props;
        props.WheelStep = 0;
        props.ClickIconToMute = false;

        var hidden = ElementCatalog.Create(ElementType.Volume, []);
        hidden.Visible = false;

        Assert.False(InteractionTargets.IsInteractive(off));
        Assert.False(InteractionTargets.IsInteractive(hidden));
        Assert.False(InteractionTargets.Any([off, hidden]));
        Assert.False(InteractionTargets.Any(null));
    }

    // ---- Hover dim skips the clickable element ----

    [Fact]
    public void HoverDim_SkipsClickableElement_DimsOthers()
    {
        var rules = new VisibilityRules { HoverDim = true, HoverOpacity = 0.2 };
        LayoutRect[] bounds = [new(0, 0, 100, 100), new(0, 0, 100, 100)];
        var snapshot = new VisibilitySnapshot(null, false, true, 0, (50, 50), bounds, ClickableIndex: 0);

        var decision = VisibilityEngine.Evaluate(rules, snapshot);

        Assert.Equal(1.0, decision.PerElementOpacity[0]);
        Assert.Equal(0.2, decision.PerElementOpacity[1]);
    }

    [Fact]
    public void HoverDim_WithoutClickable_DimsAllHovered()
    {
        var rules = new VisibilityRules { HoverDim = true, HoverOpacity = 0.2 };
        LayoutRect[] bounds = [new(0, 0, 100, 100)];
        var snapshot = new VisibilitySnapshot(null, false, true, 0, (50, 50), bounds);

        Assert.Equal(0.2, VisibilityEngine.Evaluate(rules, snapshot).PerElementOpacity[0]);
    }

    // ---- VolumeMonitor.Invalidate ----

    [Fact]
    public void VolumeMonitor_Invalidate_ForcesReread()
    {
        var clock = new ManualClock();
        var provider = new CountingProvider();
        var monitor = new VolumeMonitor(provider, clock);

        monitor.Update();
        clock.MonotonicMs = 50;
        monitor.Update();
        Assert.Equal(1, provider.Reads);

        monitor.Invalidate();
        monitor.Update();
        Assert.Equal(2, provider.Reads);
    }

    // ---- Config ----

    [Fact]
    public void Normalizer_RepairsInteractionAndVolumeFields()
    {
        var config = DefaultConfig.Create();
        config.Interaction.Mode = (ClickMode)42;
        config.Interaction.Modifier = (ClickModifier)42;
        var volume = ElementCatalog.Create(ElementType.Volume, []);
        var props = (VolumeProps)volume.Props;
        props.WheelStep = 5;
        config.Layouts[0].Elements.Add(volume);

        ConfigNormalizer.Normalize(config);

        Assert.Equal(ClickMode.Hover, config.Interaction.Mode);
        Assert.Equal(ClickModifier.Ctrl, config.Interaction.Modifier);
        Assert.Equal(VolumeProps.MaxWheelStep, props.WheelStep);
    }

    [Fact]
    public void Normalizer_NaNWheelStep_FallsBackToDefault()
    {
        var element = ElementCatalog.Create(ElementType.Volume, []);
        ((VolumeProps)element.Props).WheelStep = double.NaN;

        ConfigNormalizer.NormalizeElement(element);

        Assert.Equal(VolumeProps.DefaultWheelStep, ((VolumeProps)element.Props).WheelStep);
    }

    [Fact]
    public void UnknownClickModeInJson_FallsBackToHover()
    {
        var root = JsonNode.Parse(ConfigSerializer.Serialize(DefaultConfig.Create()))!.AsObject();
        root["Interaction"]!["Mode"] = "Telepathy";
        root["Interaction"]!["Modifier"] = "Hyper";

        var back = ConfigSerializer.Deserialize(root.ToJsonString());

        Assert.Equal(ClickMode.Hover, back.Interaction.Mode);
        Assert.Equal(ClickModifier.Ctrl, back.Interaction.Modifier);
    }

    [Fact]
    public void Interaction_RoundTrip()
    {
        var config = DefaultConfig.Create();
        config.Interaction.Mode = ClickMode.Modifier;
        config.Interaction.Modifier = ClickModifier.Alt;
        var volume = ElementCatalog.Create(ElementType.Volume, []);
        ((VolumeProps)volume.Props).WheelStep = 0.05;
        ((VolumeProps)volume.Props).ClickIconToMute = false;
        config.Layouts[0].Elements.Add(volume);

        var back = ConfigSerializer.Deserialize(ConfigSerializer.Serialize(config));

        Assert.Equal(ClickMode.Modifier, back.Interaction.Mode);
        Assert.Equal(ClickModifier.Alt, back.Interaction.Modifier);
        var props = Assert.IsType<VolumeProps>(back.Layouts[0].Elements.Last(e => e.Type == ElementType.Volume).Props);
        Assert.Equal(0.05, props.WheelStep);
        Assert.False(props.ClickIconToMute);
    }

    [Fact]
    public void OldConfig_WithoutNewFields_GetsDefaults()
    {
        var config = DefaultConfig.Create();
        config.Layouts[0].Elements.Add(ElementCatalog.Create(ElementType.Volume, []));
        var root = JsonNode.Parse(ConfigSerializer.Serialize(config))!.AsObject();
        Assert.True(root.Remove("Interaction"));
        foreach (var layout in root["Layouts"]!.AsArray())
        {
            foreach (var element in layout!["Elements"]!.AsArray())
            {
                if (element!["Props"] is JsonObject props)
                {
                    props.Remove("WheelStep");
                    props.Remove("ClickIconToMute");
                }
            }
        }

        var back = ConfigSerializer.Deserialize(root.ToJsonString());

        Assert.Equal(ClickMode.Hover, back.Interaction.Mode);
        Assert.Equal(ClickModifier.Ctrl, back.Interaction.Modifier);
        var volume = Assert.IsType<VolumeProps>(back.Layouts[0].Elements.Last(e => e.Type == ElementType.Volume).Props);
        Assert.Equal(VolumeProps.DefaultWheelStep, volume.WheelStep);
        Assert.True(volume.ClickIconToMute);
    }

    private sealed class ManualClock : IClock
    {
        public long MonotonicMs { get; set; }
    }

    private sealed class CountingProvider : IVolumeProvider
    {
        public int Reads { get; private set; }

        public VolumeState? Read()
        {
            Reads++;
            return new VolumeState(0.5, false);
        }
    }
}
