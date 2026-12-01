using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Presentation;

namespace LyricOverlay.Core.Tests.V3;

public sealed class RenderDemandTests
{
    private static LayoutScheme Layout(params Element[] elements)
    {
        var layout = new LayoutScheme { Id = "l" };
        layout.Elements.AddRange(elements);
        return layout;
    }

    private static Element E(ElementType type, bool visible = true, DynamicsMode mode = DynamicsMode.FollowGlobal)
        => new() { Type = type, Visible = visible, Dynamics = new ElementDynamics { Mode = mode }, Props = ElementCatalog.CreateProps(type) };

    [Fact]
    public void Visible_spectrum_needs_spectrum_and_features()
    {
        var demand = RenderDemand.For(Layout(E(ElementType.Spectrum)), new DynamicsConfig(), false, true);
        Assert.Equal(new RenderDemand(true, true), demand);
    }

    [Fact]
    public void Hidden_elements_and_disabled_dynamics_need_nothing()
    {
        Assert.Equal(default, RenderDemand.For(Layout(E(ElementType.Spectrum, visible: false)), new DynamicsConfig(), false, true));
        var demand = RenderDemand.For(Layout(E(ElementType.Karaoke)), new DynamicsConfig { Enabled = false }, false, true);
        Assert.Equal(default, demand);
    }

    [Fact]
    public void Dynamics_off_element_needs_no_features()
    {
        Assert.Equal(default, RenderDemand.For(Layout(E(ElementType.Karaoke, mode: DynamicsMode.Off)), new DynamicsConfig(), false, true));
        Assert.Equal(new RenderDemand(false, true), RenderDemand.For(Layout(E(ElementType.Karaoke)), new DynamicsConfig(), false, true));
    }

    [Fact]
    public void Editing_or_hidden_overlay_or_no_layout_needs_nothing()
    {
        var layout = Layout(E(ElementType.Spectrum));
        Assert.Equal(default, RenderDemand.For(layout, new DynamicsConfig(), true, true));
        Assert.Equal(default, RenderDemand.For(layout, new DynamicsConfig(), false, false));
        Assert.Equal(default, RenderDemand.For(null, new DynamicsConfig(), false, true));
    }

    [Theory]
    [InlineData(DynamicsMode.FollowGlobal, 0.5, 1.5, 1.5)]
    [InlineData(DynamicsMode.Off, 0.5, 1.5, 0)]
    [InlineData(DynamicsMode.Custom, 0.5, 1.5, 0.75)]
    [InlineData(DynamicsMode.Custom, 2.0, 2.0, 2.0)]
    public void Intensity_combines_global_and_custom(DynamicsMode mode, double element, double global, double expected)
    {
        var value = Dynamics.Intensity(new ElementDynamics { Mode = mode, Intensity = element }, new DynamicsConfig { Intensity = global });
        Assert.Equal(expected, value, 6);
    }

    [Fact]
    public void Throttle_admits_once_per_interval_with_tolerance()
    {
        var throttle = new FrameThrottle(1000.0 / 30);
        Assert.True(throttle.TryAdvance(0));
        Assert.False(throttle.TryAdvance(16.7));
        Assert.True(throttle.TryAdvance(33.3));
        Assert.False(throttle.TryAdvance(50));
        throttle.Reset();
        Assert.True(throttle.TryAdvance(51));
    }
}

public sealed class SecondaryLinesTests
{
    private static readonly LyricLine Line = new(1, "原文", "translation", "romaji");

    [Theory]
    [InlineData(SecondaryLineMode.None, new string[0])]
    [InlineData(SecondaryLineMode.Translation, new[] { "translation" })]
    [InlineData(SecondaryLineMode.Romanization, new[] { "romaji" })]
    [InlineData(SecondaryLineMode.TranslationAndRomanization, new[] { "romaji", "translation" })]
    public void Modes_select_lines(SecondaryLineMode mode, string[] expected)
        => Assert.Equal(expected, SecondaryLines.For(Line, mode));

    [Fact]
    public void Missing_texts_are_skipped()
    {
        Assert.Equal(new[] { "t" }, SecondaryLines.For(new LyricLine(1, "x", "t", " "), SecondaryLineMode.TranslationAndRomanization));
        Assert.Empty(SecondaryLines.For(null, SecondaryLineMode.Translation));
    }
}

public sealed class RatioRowsTests
{
    private static string? Text(PartKind kind) => kind switch
    {
        PartKind.Elapsed => "1:02",
        PartKind.Total => "3:45",
        PartKind.Percent => "27%",
        _ => null,
    };

    [Fact]
    public void Parts_join_per_row_in_order()
    {
        var props = new ProgressProps();
        props.Parts = new() { new(PartKind.Elapsed, PartPlacement.Left), new(PartKind.Total, PartPlacement.Left), new(PartKind.Percent, PartPlacement.Bottom) };
        var rows = RatioRows.Plan(props, Text, " / ");
        Assert.Equal("1:02 / 3:45", rows.Left);
        Assert.Equal("27%", rows.Bottom);
        Assert.Null(rows.Top);
        Assert.False(rows.IsPlainText);
    }

    [Fact]
    public void Bar_style_moves_center_to_top_but_ring_keeps_it()
    {
        var props = new ProgressProps { Style = RatioStyle.Bar };
        props.Parts = new() { new(PartKind.Percent, PartPlacement.Center) };
        Assert.Equal("27%", RatioRows.Plan(props, Text, " ").Top);

        props.Style = RatioStyle.Ring;
        var ring = RatioRows.Plan(props, Text, " ");
        Assert.Equal("27%", ring.Center);
        Assert.Null(ring.Top);
    }

    [Fact]
    public void None_style_merges_everything_into_top_and_skips_empty_parts()
    {
        var props = new ProgressProps { Style = RatioStyle.None };
        props.Parts = new() { new(PartKind.Elapsed, PartPlacement.Left), new(PartKind.Remaining, PartPlacement.Right), new(PartKind.Total, PartPlacement.Bottom) };
        var rows = RatioRows.Plan(props, Text, " / ");
        Assert.Equal("1:02 / 3:45", rows.Top);
        Assert.Null(rows.Left);
        Assert.Null(rows.Bottom);
        Assert.True(rows.IsPlainText);
    }

    [Fact]
    public void Separator_by_type()
    {
        Assert.Equal(" / ", RatioRows.SeparatorFor(ElementType.Progress));
        Assert.Equal(" ", RatioRows.SeparatorFor(ElementType.Volume));
    }
}

public sealed class SpectrumGeometryTests
{
    private static LayoutRect[] Run(float[] bands, double w, double h, SpectrumProps props, double floor = 0)
    {
        var bars = new LayoutRect[bands.Length];
        var n = SpectrumGeometry.Layout(bands, w, h, props, floor, bars);
        return bars[..n];
    }

    [Fact]
    public void Up_grows_from_bottom_with_gaps()
    {
        var bars = Run(new[] { 1f, 0.5f }, 22, 100, new SpectrumProps { Gap = 2, Growth = SpectrumGrowth.Up });
        Assert.Equal(new LayoutRect(0, 0, 10, 100), bars[0]);
        Assert.Equal(new LayoutRect(12, 50, 10, 50), bars[1]);
    }

    [Fact]
    public void Down_and_right_grow_from_origin()
    {
        Assert.Equal(new LayoutRect(0, 0, 10, 25), Run(new[] { 0.25f }, 10, 100, new SpectrumProps { Growth = SpectrumGrowth.Down })[0]);
        Assert.Equal(new LayoutRect(0, 0, 25, 10), Run(new[] { 0.25f }, 100, 10, new SpectrumProps { Growth = SpectrumGrowth.Right })[0]);
        Assert.Equal(new LayoutRect(75, 0, 25, 10), Run(new[] { 0.25f }, 100, 10, new SpectrumProps { Growth = SpectrumGrowth.Left })[0]);
    }

    [Fact]
    public void Mirror_is_one_rect_centered_on_axis()
    {
        var bar = Run(new[] { 0.5f }, 10, 100, new SpectrumProps { Mirror = true })[0];
        Assert.Equal(new LayoutRect(0, 25, 10, 50), bar);
    }

    [Fact]
    public void Floor_is_minimum_and_values_are_clamped()
    {
        var bars = Run(new[] { 0f, 2f, -1f }, 30, 100, new SpectrumProps { Gap = 0 }, floor: 4);
        Assert.Equal(4, bars[0].Height, 6);
        Assert.Equal(100, bars[1].Height, 6);
        Assert.Equal(4, bars[2].Height, 6);
    }

    [Fact]
    public void Empty_or_degenerate_sizes_write_nothing()
    {
        Assert.Empty(Run(Array.Empty<float>(), 10, 10, new SpectrumProps()));
        Assert.Empty(Run(new[] { 1f }, 0, 10, new SpectrumProps()));
    }

    [Fact]
    public void Blend_keeps_from_alpha()
    {
        Assert.Equal(0x80FFFFFFu, SpectrumGeometry.Blend(0x80000000, 0xFFFFFFFF, 1));
        Assert.Equal(0xFF808080u, SpectrumGeometry.Blend(0xFF000000, 0xFFFFFFFF, 0.5019608));
        Assert.Equal(0xFF000000u, SpectrumGeometry.Blend(0xFF000000, 0xFFFFFFFF, -3));
        Assert.Equal(48 + 47 * 2, SpectrumGeometry.MinCrossLength(new SpectrumProps()));
    }
}
