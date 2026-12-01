using LyricOverlay.Core.Editor;

namespace LyricOverlay.Core.Tests.V3;

public sealed class EditorLayerOrderTests
{
    [Fact]
    public void Move_ToFront_MovesItemToLastSlot()
    {
        var list = new List<string> { "a", "b", "c" };

        var changed = LayerOrder.Move(list, 0, LayerMove.ToFront);

        Assert.True(changed);
        Assert.Equal(new[] { "b", "c", "a" }, list);
    }

    [Fact]
    public void Move_ToBack_MovesItemToFirstSlot()
    {
        var list = new List<string> { "a", "b", "c" };

        LayerOrder.Move(list, 2, LayerMove.ToBack);

        Assert.Equal(new[] { "c", "a", "b" }, list);
    }

    [Fact]
    public void Move_AlreadyFrontOrBack_IsNoOp()
    {
        var list = new List<string> { "a", "b" };

        Assert.False(LayerOrder.Move(list, 1, LayerMove.ToFront));
        Assert.False(LayerOrder.Move(list, 0, LayerMove.ToBack));
        Assert.Equal(new[] { "a", "b" }, list);
    }

    [Fact]
    public void Move_ForwardAndBackward_ShiftOneSlot()
    {
        var list = new List<string> { "a", "b", "c" };

        LayerOrder.Move(list, 0, LayerMove.Forward);
        Assert.Equal(new[] { "b", "a", "c" }, list);

        LayerOrder.Move(list, 1, LayerMove.Backward);
        Assert.Equal(new[] { "a", "b", "c" }, list);
    }

    [Fact]
    public void Move_OutOfRange_IsNoOp()
    {
        var list = new List<string> { "a" };

        Assert.False(LayerOrder.Move(list, -1, LayerMove.ToFront));
        Assert.False(LayerOrder.Move(list, 5, LayerMove.ToBack));
    }

    [Fact]
    public void MoveTo_InsertsAtDropIndex()
    {
        var list = new List<string> { "a", "b", "c", "d" };

        LayerOrder.MoveTo(list, 0, 2);

        // Remove-then-insert: a lands between c and d, the classic drop-slot semantics.
        Assert.Equal(new[] { "b", "c", "a", "d" }, list);
    }

    [Fact]
    public void MoveTo_ClampsTarget()
    {
        var list = new List<string> { "a", "b" };

        LayerOrder.MoveTo(list, 0, 99);

        Assert.Equal(new[] { "b", "a" }, list);
    }

    [Fact]
    public void MoveTo_SameIndex_IsNoOp()
    {
        var list = new List<string> { "a", "b" };

        Assert.False(LayerOrder.MoveTo(list, 1, 1));
        Assert.Equal(new[] { "a", "b" }, list);
    }
}
