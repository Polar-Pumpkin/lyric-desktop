using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Tests.V3;

public sealed class EditorDocumentTests
{
    private const double CanvasW = 1920;
    private const double CanvasH = 1040;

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

    // ---- selection ----

    [Fact]
    public void SelectOnly_ReplacesSelection_AndRaisesEvent()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress);
        var raised = 0;
        doc.SelectionChanged += () => raised++;

        doc.SelectOnly(layout.Elements[0].Id);
        doc.SelectOnly(layout.Elements[1].Id);

        Assert.Equal(new[] { layout.Elements[1].Id }, doc.Selection);
        Assert.Equal(2, raised);
    }

    [Fact]
    public void SetSelection_IgnoresUnknownIds_AndSameSetRaisesNothing()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        var raised = 0;
        doc.SelectionChanged += () => raised++;

        doc.SetSelection(new[] { layout.Elements[0].Id, "ghost" });
        doc.SetSelection(new[] { layout.Elements[0].Id });

        Assert.Single(doc.Selection);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Toggle_AddsAndRemoves()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress);

        doc.Toggle(layout.Elements[0].Id);
        doc.Toggle(layout.Elements[1].Id);
        doc.Toggle(layout.Elements[0].Id);

        Assert.Equal(new[] { layout.Elements[1].Id }, doc.Selection);
    }

    [Fact]
    public void SelectAll_SelectsEveryElement()
    {
        var (doc, _, _) = Create(ElementType.Cover, ElementType.Progress, ElementType.Volume);

        doc.SelectAll();

        Assert.Equal(3, doc.Selection.Count);
    }

    // ---- add / delete / duplicate with undo ----

    [Fact]
    public void Add_SelectsNewElement_AndUndoRemovesIt()
    {
        var (doc, layout, _) = Create(ElementType.Cover);

        var added = doc.Add(ElementType.Spectrum);

        Assert.NotNull(added);
        Assert.Equal(2, layout.Elements.Count);
        Assert.Equal(new[] { added!.Id }, doc.Selection);

        Assert.True(doc.Undo());

        Assert.Single(layout.Elements);
        Assert.Empty(doc.Selection);

        Assert.True(doc.Redo());

        Assert.Equal(2, layout.Elements.Count);
    }

    [Fact]
    public void DeleteSelected_RemovesAllSelected_AsOneUndoStep()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress, ElementType.Volume);
        doc.SetSelection(new[] { layout.Elements[0].Id, layout.Elements[2].Id });

        var removed = doc.DeleteSelected();

        Assert.Equal(2, removed);
        Assert.Single(layout.Elements);
        Assert.Empty(doc.Selection);

        Assert.True(doc.Undo());

        Assert.Equal(3, layout.Elements.Count);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void DeleteSelected_WithNothingSelected_LeavesNoUndoStep()
    {
        var (doc, _, _) = Create(ElementType.Cover);

        Assert.Equal(0, doc.DeleteSelected());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void DuplicateSelected_CopiesAreSelected_AndUndoIsOneStep()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress);
        var sourceIds = layout.Elements.Select(e => e.Id).ToList();
        doc.SelectAll();

        var copied = doc.DuplicateSelected();

        Assert.Equal(2, copied);
        Assert.Equal(4, layout.Elements.Count);
        Assert.Equal(4, layout.Elements.Select(e => e.Id).Distinct().Count());
        Assert.DoesNotContain(doc.Selection, sourceIds.Contains);

        Assert.True(doc.Undo());

        Assert.Equal(2, layout.Elements.Count);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Undo_RestoresDeletedElementContent()
    {
        var (doc, layout, _) = Create(ElementType.Progress);
        layout.Elements[0].Frame.OffsetX = 0.123;
        var id = layout.Elements[0].Id;
        doc.SelectOnly(id);
        doc.DeleteSelected();

        doc.Undo();

        Assert.Equal(0.123, layout.Elements[0].Frame.OffsetX);
        Assert.Equal(id, layout.Elements[0].Id);
    }

    [Fact]
    public void Undo_RaisesContentChanged_AndPrunesSelectionOfRemovedIds()
    {
        var (doc, _, _) = Create(ElementType.Cover);
        var added = doc.Add(ElementType.Volume)!;
        var changed = 0;
        doc.ContentChanged += () => changed++;

        doc.Undo();

        Assert.Equal(1, changed);
        Assert.DoesNotContain(added.Id, doc.Selection);
    }

    [Fact]
    public void Reset_ClearsHistoryAndSelection()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectOnly(layout.Elements[0].Id);
        doc.DeleteSelected();

        doc.Reset();

        Assert.False(doc.CanUndo);
        Assert.False(doc.CanRedo);
        Assert.Empty(doc.Selection);
    }

    // ---- layer order ----

    [Fact]
    public void MoveLayer_MovesSingleSelection()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress, ElementType.Volume);
        var first = layout.Elements[0].Id;
        doc.SelectOnly(first);

        Assert.True(doc.MoveLayer(LayerMove.ToFront));

        Assert.Equal(first, layout.Elements[2].Id);
        Assert.True(doc.Undo());
        Assert.Equal(first, layout.Elements[0].Id);
    }

    [Fact]
    public void MoveLayer_NoOp_LeavesNoUndoStep()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress);
        doc.SelectOnly(layout.Elements[1].Id);

        Assert.False(doc.MoveLayer(LayerMove.ToFront));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void MoveLayer_RequiresExactlyOneSelected()
    {
        var (doc, _, _) = Create(ElementType.Cover, ElementType.Progress);
        doc.SelectAll();

        Assert.False(doc.MoveLayer(LayerMove.ToBack));
    }

    // ---- nudge ----

    [Fact]
    public void Nudge_ShiftsOffsetsByDipsOverCanvas()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        var frame = layout.Elements[0].Frame;
        var (x, y) = (frame.OffsetX, frame.OffsetY);
        doc.SelectAll();

        doc.Nudge(10, -5, CanvasW, CanvasH);

        Assert.Equal(x + 10 / CanvasW, frame.OffsetX, 9);
        Assert.Equal(y - 5 / CanvasH, frame.OffsetY, 9);
    }

    [Fact]
    public void Nudge_WithinWindow_IsOneUndoStep()
    {
        var (doc, layout, clock) = Create(ElementType.Cover);
        var start = layout.Elements[0].Frame.OffsetX;
        doc.SelectAll();

        for (var i = 0; i < 5; i++)
        {
            doc.Nudge(1, 0, CanvasW, CanvasH);
            clock.Advance(100);
        }

        doc.Undo();

        Assert.Equal(start, layout.Elements[0].Frame.OffsetX, 9);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Nudge_WithNothingSelected_DoesNothing()
    {
        var (doc, _, _) = Create(ElementType.Cover);

        doc.Nudge(1, 1, CanvasW, CanvasH);

        Assert.False(doc.CanUndo);
    }

    // ---- drag ----

    [Fact]
    public void MoveFrom_AppliesDeltaToStartFrames()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress);
        doc.SelectAll();
        var start = layout.Elements.ToDictionary(e => e.Id, e => e.Frame.Clone());

        doc.Checkpoint();
        doc.MoveFrom(start, 96, 52, CanvasW, CanvasH);
        doc.MoveFrom(start, 192, 104, CanvasW, CanvasH);

        foreach (var element in layout.Elements)
        {
            Assert.Equal(start[element.Id].OffsetX + 0.1, element.Frame.OffsetX, 9);
            Assert.Equal(start[element.Id].OffsetY + 0.1, element.Frame.OffsetY, 9);
        }

        doc.Undo();

        foreach (var element in layout.Elements)
        {
            Assert.Equal(start[element.Id].OffsetX, element.Frame.OffsetX, 9);
        }
    }

    // ---- resize ----

    [Fact]
    public void ResizeTo_StoresDesignUnitSize_AndKeepsTopLeft()
    {
        var (doc, layout, _) = Create(ElementType.Spectrum);
        var element = layout.Elements[0];
        const double scale = 2;
        var rect = new LayoutRect(300, 200, 600, 240);

        doc.ResizeTo(element.Id, rect, scale, CanvasW, CanvasH);

        Assert.Equal(300, element.Frame.Width, 6);
        Assert.Equal(120, element.Frame.Height, 6);
        var placed = FrameMath.TopLeft(element.Frame, rect.Width, rect.Height, CanvasW, CanvasH);
        Assert.Equal(300, placed.Left, 6);
        Assert.Equal(200, placed.Top, 6);
    }

    [Fact]
    public void ResizeTo_AutoHeightElement_KeepsHeightFollowingContent()
    {
        var (doc, layout, _) = Create(ElementType.Progress);
        var element = layout.Elements[0];
        var before = element.Frame.Height;

        doc.ResizeTo(element.Id, new LayoutRect(100, 100, 500, 40), 1, CanvasW, CanvasH);

        Assert.Equal(500, element.Frame.Width, 6);
        Assert.Equal(before, element.Frame.Height);
    }

    // ---- preset positions ----

    [Fact]
    public void ApplyPreset_TopLeft_InsetsByMargin()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectAll();

        doc.ApplyPreset(Anchor.TopLeft, CanvasW, CanvasH);

        var frame = layout.Elements[0].Frame;
        Assert.Equal(Anchor.TopLeft, frame.Anchor);
        Assert.Equal(EditorDocument.PresetMargin / CanvasW, frame.OffsetX, 9);
        Assert.Equal(EditorDocument.PresetMargin / CanvasH, frame.OffsetY, 9);
    }

    [Fact]
    public void ApplyPreset_BottomRight_InsetsInward()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectAll();

        doc.ApplyPreset(Anchor.BottomRight, CanvasW, CanvasH);

        var frame = layout.Elements[0].Frame;
        Assert.Equal(-EditorDocument.PresetMargin / CanvasW, frame.OffsetX, 9);
        Assert.Equal(-EditorDocument.PresetMargin / CanvasH, frame.OffsetY, 9);
    }

    [Fact]
    public void ApplyPreset_Center_HasNoOffset()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectAll();

        doc.ApplyPreset(Anchor.Center, CanvasW, CanvasH);

        Assert.Equal(0, layout.Elements[0].Frame.OffsetX, 9);
        Assert.Equal(0, layout.Elements[0].Frame.OffsetY, 9);
    }

    [Fact]
    public void ApplyPreset_Undoable()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        var before = layout.Elements[0].Frame.Anchor;
        doc.SelectAll();
        doc.ApplyPreset(Anchor.BottomLeft, CanvasW, CanvasH);

        doc.Undo();

        Assert.Equal(before, layout.Elements[0].Frame.Anchor);
    }

    // ---- align / distribute ----

    private static Func<string, LayoutRect?> BoundsFrom(IDictionary<string, LayoutRect> map) =>
        id => map.TryGetValue(id, out var rect) ? rect : null;

    [Fact]
    public void Align_NeedsTwoElements()
    {
        var (doc, layout, _) = Create(ElementType.Cover);
        doc.SelectAll();
        var bounds = new Dictionary<string, LayoutRect> { [layout.Elements[0].Id] = new(10, 10, 100, 100) };

        Assert.False(doc.Align(AlignMode.Left, BoundsFrom(bounds), CanvasW, CanvasH));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Align_Left_MovesAllToUnionLeft()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Volume);
        foreach (var e in layout.Elements)
        {
            e.Frame.Anchor = Anchor.TopLeft;
        }

        var a = layout.Elements[0];
        var b = layout.Elements[1];
        var bounds = new Dictionary<string, LayoutRect>
        {
            [a.Id] = new(100, 50, 200, 80),
            [b.Id] = new(400, 300, 150, 60),
        };
        doc.SelectAll();

        Assert.True(doc.Align(AlignMode.Left, BoundsFrom(bounds), CanvasW, CanvasH));

        Assert.Equal(100, FrameMath.TopLeft(a.Frame, 200, 80, CanvasW, CanvasH).Left, 6);
        Assert.Equal(100, FrameMath.TopLeft(b.Frame, 150, 60, CanvasW, CanvasH).Left, 6);
        Assert.Equal(300, FrameMath.TopLeft(b.Frame, 150, 60, CanvasW, CanvasH).Top, 6);
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Distribute_NeedsThreeElements()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Volume);
        var bounds = layout.Elements.ToDictionary(e => e.Id, _ => new LayoutRect(0, 0, 50, 50));
        doc.SelectAll();

        Assert.False(doc.Distribute(true, BoundsFrom(bounds), CanvasW, CanvasH));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Distribute_Horizontal_EvensCenterSpacing()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress, ElementType.Volume);
        foreach (var e in layout.Elements)
        {
            e.Frame.Anchor = Anchor.TopLeft;
        }

        var bounds = new Dictionary<string, LayoutRect>
        {
            [layout.Elements[0].Id] = new(0, 0, 100, 100),
            [layout.Elements[1].Id] = new(150, 0, 100, 100),
            [layout.Elements[2].Id] = new(900, 0, 100, 100),
        };
        doc.SelectAll();

        Assert.True(doc.Distribute(true, BoundsFrom(bounds), CanvasW, CanvasH));

        var middle = FrameMath.TopLeft(layout.Elements[1].Frame, 100, 100, CanvasW, CanvasH);
        Assert.Equal(450, middle.Left, 6);
        var first = FrameMath.TopLeft(layout.Elements[0].Frame, 100, 100, CanvasW, CanvasH);
        var last = FrameMath.TopLeft(layout.Elements[2].Frame, 100, 100, CanvasW, CanvasH);
        Assert.Equal(0, first.Left, 6);
        Assert.Equal(900, last.Left, 6);
    }

    [Fact]
    public void Align_SkipsElementsWithoutBounds()
    {
        var (doc, layout, _) = Create(ElementType.Cover, ElementType.Progress, ElementType.Volume);
        var bounds = new Dictionary<string, LayoutRect>
        {
            [layout.Elements[0].Id] = new(0, 0, 100, 100),
            [layout.Elements[1].Id] = new(200, 0, 100, 100),
        };
        doc.SelectAll();

        Assert.True(doc.Align(AlignMode.Top, BoundsFrom(bounds), CanvasW, CanvasH));
    }
}
