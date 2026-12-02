using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.Core.Tests.V3;

public sealed class InspectorTests
{
    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; private set; }

        public void Advance(long ms) => MonotonicMs += ms;
    }

    private static (EditorDocument Doc, LayoutScheme Layout, FakeClock Clock) Create(params ElementType[] types)
    {
        var layout = new LayoutScheme { Id = "l1", Name = "t" };
        foreach (var type in types)
        {
            layout.Elements.Add(ElementCatalog.Create(type, layout.Elements.Select(e => e.Id)));
        }

        var clock = new FakeClock();
        return (new EditorDocument(() => layout, clock), layout, clock);
    }

    // ---- schema tiers ----

    public static TheoryData<ElementType> AllTypes()
    {
        var data = new TheoryData<ElementType>();
        foreach (var type in ElementCatalog.All)
        {
            data.Add(type);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void EveryType_ShowsFourToSixBasicParameters(ElementType type)
    {
        var element = ElementCatalog.Create(type, []);
        var basic = InspectorModel.Build([element]).Basic;
        Assert.InRange(basic.Count, 4, 6);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void EverySchemaParameter_AppearsInBasicOrAdvanced(ElementType type)
    {
        var element = ElementCatalog.Create(type, []);
        var page = InspectorModel.Build([element]);
        var shown = page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields)).Select(f => f.Spec.Path).ToHashSet();
        var applicable = ParamSchema.For(type).Where(s => s.AppliesTo(element)).Select(s => s.Path);
        Assert.All(applicable, path => Assert.Contains(path, shown));
    }

    [Fact]
    public void Advanced_IsGroupedBySchemaGroup()
    {
        var page = InspectorModel.Build([ElementCatalog.Create(ElementType.Lyrics, [])]);
        var names = page.Advanced.Select(g => g.Name).ToList();
        Assert.Equal(names.Distinct().Count(), names.Count);
        Assert.Contains("位置", names);
        Assert.Contains("歌词", names);
    }

    // ---- multi-select ----

    [Fact]
    public void MultiSelect_ShowsOnlySharedParameters()
    {
        var lyrics = ElementCatalog.Create(ElementType.Lyrics, []);
        var cover = ElementCatalog.Create(ElementType.Cover, ["lyrics-1"]);
        var paths = InspectorModel.SharedSpecs([lyrics, cover]).Select(s => s.Path).ToList();

        Assert.Contains("Opacity", paths);
        Assert.Contains("Frame.Width", paths);
        Assert.DoesNotContain("Props.FontSize", paths);
        Assert.DoesNotContain("Props.CornerRadius", paths);
    }

    [Fact]
    public void MultiSelect_DropsParametersHiddenOnAnyElement()
    {
        var lyrics = ElementCatalog.Create(ElementType.Lyrics, []);
        var karaoke = ElementCatalog.Create(ElementType.Karaoke, ["x"]);
        var paths = InspectorModel.SharedSpecs([lyrics, karaoke]).Select(s => s.Path).ToList();

        Assert.Contains("Props.FontSize", paths);
        Assert.DoesNotContain("Frame.Height", paths); // karaoke sizes its own height
    }

    [Fact]
    public void MultiSelect_MarksDifferingValuesMixed()
    {
        var a = ElementCatalog.Create(ElementType.Cover, []);
        var b = ElementCatalog.Create(ElementType.Cover, [a.Id]);
        b.Opacity = 0.5;
        var page = InspectorModel.Build([a, b]);

        Assert.True(page.Basic.Single(f => f.Spec.Path == "Opacity").Mixed);
        Assert.False(page.Basic.Single(f => f.Spec.Path == "Frame.Width").Mixed);
    }

    [Fact]
    public void Parts_CompareByContent()
    {
        var a = ElementCatalog.Create(ElementType.Progress, []);
        var b = ElementCatalog.Create(ElementType.Progress, [a.Id]);
        var page = InspectorModel.Build([a, b]);
        Assert.False(page.Basic.Single(f => f.Spec.Path == "Props.Parts").Mixed);
    }

    // ---- search ----

    [Fact]
    public void Search_MatchesLabelAcrossTiers()
    {
        var page = InspectorModel.Build([ElementCatalog.Create(ElementType.Lyrics, [])], "字");
        var paths = page.Basic.Concat(page.Advanced.SelectMany(g => g.Fields)).Select(f => f.Spec.Path).ToList();

        Assert.Contains("Props.FontSize", paths); // 字号, basic
        Assert.Contains("Props.Font", paths);     // 字体, advanced
        Assert.DoesNotContain("Opacity", paths);
    }

    [Fact]
    public void Search_NoMatch_IsEmpty()
        => Assert.True(InspectorModel.Build([ElementCatalog.Create(ElementType.Cover, [])], "不存在的参数").IsEmpty);

    // ---- SetParam and undo ----

    [Fact]
    public void SetParam_AppliesToSelection_AndUndoes()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Lyrics);
        doc.SelectAll();

        Assert.True(doc.SetParam("Opacity", 0.4));
        Assert.All(layout.Elements, e => Assert.Equal(0.4, e.Opacity));

        Assert.True(doc.Undo());
        Assert.All(layout.Elements, e => Assert.Equal(1.0, e.Opacity));
    }

    [Fact]
    public void SetParam_ClampsThroughSchema()
    {
        var (doc, layout, _) = Create(ElementType.Lyrics);
        doc.SelectAll();
        doc.SetParam("Props.FontSize", 9999.0);
        Assert.Equal(400, ((LyricsProps)layout.Elements[0].Props).FontSize);
    }

    [Fact]
    public void SetParam_SameValue_IsNoOpWithoutUndoStep()
    {
        var (doc, _, _) = Create(ElementType.Cover);
        doc.SelectAll();
        Assert.False(doc.SetParam("Opacity", 1));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void SetParam_SkipsElementsWithoutTheParameter()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Lyrics);
        doc.SelectAll();
        Assert.True(doc.SetParam("Props.FontSize", 50.0));
        Assert.Equal(50, ((LyricsProps)layout.Elements[1].Props).FontSize);
    }

    [Fact]
    public void SetParam_Coalesced_SliderDragIsOneUndoStep()
    {
        var (doc, layout, clock) = Create(ElementType.Cover);
        doc.SelectAll();
        foreach (var value in new[] { 0.9, 0.8, 0.7, 0.6 })
        {
            doc.SetParam("Opacity", value, coalesce: true);
            clock.Advance(100);
        }

        Assert.True(doc.Undo());
        Assert.Equal(1.0, layout.Elements[0].Opacity);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void SetParam_CoalesceDoesNotMergeDifferentParameters()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectAll();
        doc.SetParam("Opacity", 0.5, coalesce: true);
        doc.SetParam("Frame.Width", 123.0, coalesce: true);

        doc.Undo();
        Assert.Equal(0.5, layout.Elements[0].Opacity);
    }

    [Fact]
    public void SetParam_ListValue_IsCopiedPerElement()
    {
        var (doc, layout, _) = Create(ElementType.Progress, ElementType.Volume);
        doc.SelectAll();
        var parts = new List<Part> { new(PartKind.Elapsed, PartPlacement.Left) };
        doc.SetParam("Props.Parts", parts);

        var a = ((RatioProps)layout.Elements[0].Props).Parts;
        var b = ((RatioProps)layout.Elements[1].Props).Parts;
        Assert.NotSame(a, b);
        Assert.NotSame(parts, a);
        Assert.Single(a);
    }

    // ---- layer panel ----

    [Fact]
    public void RenameAndSetVisible_AreUndoable()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        var id = layout.Elements[0].Id;

        Assert.True(doc.Rename(id, "  封面A "));
        Assert.True(doc.SetVisible(id, false));
        Assert.Equal("封面A", layout.Elements[0].Name);
        Assert.False(layout.Elements[0].Visible);

        doc.Undo();
        doc.Undo();
        Assert.Equal("", layout.Elements[0].Name);
        Assert.True(layout.Elements[0].Visible);
    }

    [Fact]
    public void MoveLayerTo_ReordersAndUndoes()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Lyrics, ElementType.Spectrum);
        var first = layout.Elements[0].Id;

        Assert.True(doc.MoveLayerTo(first, 2));
        Assert.Equal(first, layout.Elements[2].Id);
        Assert.False(doc.MoveLayerTo(first, 2));

        doc.Undo();
        Assert.Equal(first, layout.Elements[0].Id);
    }

    // ---- style presets ----

    [Fact]
    public void ApplyStylePreset_SetsPresetValues_AsOneUndoStep()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectAll();
        var circle = StylePresets.For(ElementType.Cover).Single(p => p.Id == "cover-circle");
        var before = ((CoverProps)layout.Elements[0].Props).CornerRadius;

        Assert.True(doc.ApplyStylePreset(circle));
        Assert.NotEqual(before, ((CoverProps)layout.Elements[0].Props).CornerRadius);

        Assert.True(doc.Undo());
        Assert.Equal(before, ((CoverProps)layout.Elements[0].Props).CornerRadius);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ApplyStylePreset_OnlyTouchesElementsOfThePresetType()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Lyrics);
        doc.SelectAll();
        var lyricsBefore = ((LyricsProps)layout.Elements[1].Props).LineSpacing;

        Assert.True(doc.ApplyStylePreset(StylePresets.For(ElementType.Cover)[1]));
        Assert.Equal(lyricsBefore, ((LyricsProps)layout.Elements[1].Props).LineSpacing);
    }

    [Fact]
    public void ApplyStylePreset_WithoutMatchingSelection_IsNoOp()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Lyrics);
        doc.SelectOnly(layout.Elements[1].Id);

        Assert.False(doc.ApplyStylePreset(StylePresets.For(ElementType.Cover)[0]));
        Assert.False(doc.CanUndo);
    }
}
