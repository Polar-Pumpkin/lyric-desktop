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

    // The layer panel shows the list back to front, so list [a, b, c, d] is displayed d, c, b, a.

    [Fact]
    public void DropIndex_FrontRowAboveItself_KeepsOrder()
    {
        var list = new List<string> { "a", "b", "c", "d" };

        var changed = LayerOrder.MoveTo(list, 3, LayerOrder.DropIndex(4, displayFrom: 0, gap: 0));

        Assert.False(changed);
        Assert.Equal(new[] { "a", "b", "c", "d" }, list);
    }

    [Fact]
    public void DropIndex_BackRowAboveEverything_MovesToFront()
    {
        var list = new List<string> { "a", "b", "c", "d" };

        // Display row 3 is "a"; gap 0 is above the front-most row.
        LayerOrder.MoveTo(list, 0, LayerOrder.DropIndex(4, displayFrom: 3, gap: 0));

        Assert.Equal(new[] { "b", "c", "d", "a" }, list);
    }

    [Fact]
    public void DropIndex_FrontRowBelowEverything_MovesToBack()
    {
        var list = new List<string> { "a", "b", "c", "d" };

        // Display row 0 is "d"; gap 4 is below the back-most row.
        LayerOrder.MoveTo(list, 3, LayerOrder.DropIndex(4, displayFrom: 0, gap: 4));

        Assert.Equal(new[] { "d", "a", "b", "c" }, list);
    }

    [Fact]
    public void DropIndex_BetweenTwoRows_LandsBetweenThem()
    {
        var list = new List<string> { "a", "b", "c", "d" };

        // "d" (display row 0) dropped in gap 2, between displayed "c" and "b".
        LayerOrder.MoveTo(list, 3, LayerOrder.DropIndex(4, displayFrom: 0, gap: 2));

        Assert.Equal(new[] { "a", "b", "d", "c" }, list);
    }

    [Fact]
    public void DropIndex_GapNextToTheDraggedRow_IsNoOp()
    {
        for (var from = 0; from < 4; from++)
        {
            foreach (var gap in new[] { from, from + 1 })
            {
                var list = new List<string> { "a", "b", "c", "d" };

                var changed = LayerOrder.MoveTo(list, 3 - from, LayerOrder.DropIndex(4, from, gap));

                Assert.False(changed);
                Assert.Equal(new[] { "a", "b", "c", "d" }, list);
            }
        }
    }

    [Fact]
    public void DropIndex_ClampsGapToTheListEnds()
    {
        Assert.Equal(LayerOrder.DropIndex(3, 1, 0), LayerOrder.DropIndex(3, 1, -5));
        Assert.Equal(LayerOrder.DropIndex(3, 1, 3), LayerOrder.DropIndex(3, 1, 99));
    }

    [Fact]
    public void DropIndex_EveryDrop_InsertsTheRowBeforeTheGapRowInDisplayOrder()
    {
        for (var count = 1; count <= 5; count++)
        {
            for (var from = 0; from < count; from++)
            {
                for (var gap = 0; gap <= count; gap++)
                {
                    var list = Enumerable.Range(0, count).Select(i => $"e{i}").ToList();
                    var display = Enumerable.Reverse(list).ToList();
                    var moved = display[from];

                    // Expected: take the row out, then insert it where the gap was (counting the row's own removal).
                    var expected = display.ToList();
                    expected.RemoveAt(from);
                    expected.Insert(gap > from ? gap - 1 : gap, moved);

                    LayerOrder.MoveTo(list, list.IndexOf(moved), LayerOrder.DropIndex(count, from, gap));

                    Assert.Equal(expected, Enumerable.Reverse(list).ToList());
                }
            }
        }
    }
}
