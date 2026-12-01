using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Tests.V3;

public sealed class EditorCommandStateTests
{
    private sealed class FakeClock : IClock
    {
        public long MonotonicMs => 0;
    }

    private static EditorDocument Create(int count)
    {
        var layout = new LayoutScheme { Id = "l1", Name = "t" };
        var types = new[] { ElementType.Cover, ElementType.Progress, ElementType.Lyrics, ElementType.Volume };
        for (var i = 0; i < count; i++)
        {
            layout.Elements.Add(ElementCatalog.Create(types[i], layout.Elements.Select(e => e.Id)));
        }

        return new EditorDocument(() => layout, new FakeClock());
    }

    [Fact]
    public void EmptySelection_EnablesNothing()
    {
        var state = EditorCommandState.From(Create(2));

        Assert.False(state.HasSelection);
        Assert.False(state.CanAlign);
        Assert.False(state.CanDistribute);
        Assert.False(state.CanUndo);
        Assert.False(state.CanRedo);
    }

    [Fact]
    public void OneSelected_HasSelectionButCannotAlign()
    {
        var doc = Create(2);
        doc.SelectOnly(doc.Layout!.Elements[0].Id);

        var state = EditorCommandState.From(doc);

        Assert.True(state.HasSelection);
        Assert.Equal(1, state.SelectedCount);
        Assert.False(state.CanAlign);
    }

    [Fact]
    public void TwoSelected_CanAlignButNotDistribute()
    {
        var doc = Create(3);
        doc.SelectAll();
        doc.Toggle(doc.Layout!.Elements[2].Id);

        var state = EditorCommandState.From(doc);

        Assert.Equal(2, state.SelectedCount);
        Assert.True(state.CanAlign);
        Assert.False(state.CanDistribute);
    }

    [Fact]
    public void ThreeSelected_CanDistribute()
    {
        var doc = Create(3);
        doc.SelectAll();

        Assert.True(EditorCommandState.From(doc).CanDistribute);
    }

    [Fact]
    public void UndoRedoFlags_FollowHistory()
    {
        var doc = Create(1);
        doc.Add(ElementType.Spectrum);

        Assert.True(EditorCommandState.From(doc).CanUndo);

        doc.Undo();
        var state = EditorCommandState.From(doc);

        Assert.False(state.CanUndo);
        Assert.True(state.CanRedo);
    }
}
