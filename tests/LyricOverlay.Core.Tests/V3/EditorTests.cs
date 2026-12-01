using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Tests.V3;

public sealed class UndoHistoryTests
{
    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; private set; }

        public void Advance(long ms) => MonotonicMs += ms;
    }

    private static string[] S(params string[] items) => items;

    [Fact]
    public void Empty_HasNothingToUndoOrRedo()
    {
        var history = new UndoHistory<string[]>(new FakeClock());

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Null(history.Undo(S("x")));
        Assert.Null(history.Redo(S("x")));
    }

    [Fact]
    public void Undo_ReturnsPreviousState_AndEnablesRedo()
    {
        var history = new UndoHistory<string[]>(new FakeClock());
        history.Record(S("a"));

        var restored = history.Undo(S("b"));

        Assert.Equal(S("a"), restored);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);
    }

    [Fact]
    public void Redo_ReturnsUndoneState_AndEnablesUndoAgain()
    {
        var history = new UndoHistory<string[]>(new FakeClock());
        history.Record(S("a"));
        var current = S("b");
        var back = history.Undo(current);

        var forward = history.Redo(back!);

        Assert.Same(current, forward);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(S("a"), history.Undo(forward!));
    }

    [Fact]
    public void Record_ClearsRedo()
    {
        var history = new UndoHistory<string[]>(new FakeClock());
        history.Record(S("a"));
        history.Undo(S("b"));

        history.Record(S("c"));

        Assert.False(history.CanRedo);
    }

    [Fact]
    public void SameKeyWithinWindow_CollapsesToTheFirstSnapshot()
    {
        var clock = new FakeClock();
        var history = new UndoHistory<string[]>(clock);
        history.Record(S("start"), "nudge");
        clock.Advance(300);
        history.Record(S("mid"), "nudge");
        clock.Advance(300);
        history.Record(S("late"), "nudge");

        Assert.Equal(S("start"), history.Undo(S("end")));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void WindowSlidesWithEachRecord()
    {
        var clock = new FakeClock();
        var history = new UndoHistory<string[]>(clock);
        history.Record(S("start"), "nudge");
        for (var i = 0; i < 5; i++)
        {
            clock.Advance(800);
            history.Record(S("tick"), "nudge");
        }

        Assert.Equal(S("start"), history.Undo(S("end")));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void SameKeyAfterWindow_StartsANewEntry()
    {
        var clock = new FakeClock();
        var history = new UndoHistory<string[]>(clock);
        history.Record(S("one"), "nudge");
        clock.Advance(1500);
        history.Record(S("two"), "nudge");

        Assert.Equal(S("two"), history.Undo(S("end")));
        Assert.Equal(S("one"), history.Undo(S("two")));
    }

    [Fact]
    public void DifferentKeysAndNullKeys_NeverCollapse()
    {
        var history = new UndoHistory<string[]>(new FakeClock());
        history.Record(S("a"), "nudge");
        history.Record(S("b"), "move");
        history.Record(S("c"));
        history.Record(S("d"));

        Assert.Equal(S("d"), history.Undo(S("e")));
        Assert.Equal(S("c"), history.Undo(S("d")));
        Assert.Equal(S("b"), history.Undo(S("c")));
        Assert.Equal(S("a"), history.Undo(S("b")));
    }

    [Fact]
    public void RedoEntry_DoesNotCoalesceWithTheNextGesture()
    {
        var clock = new FakeClock();
        var history = new UndoHistory<string[]>(clock);
        history.Record(S("a"), "nudge");
        var back = history.Undo(S("b"));
        history.Redo(back!);

        history.Record(S("b"), "nudge");

        Assert.Equal(S("b"), history.Undo(S("c")));
        Assert.Equal(S("a"), history.Undo(S("b")));
    }

    [Fact]
    public void Capacity_DropsTheOldestEntries()
    {
        var history = new UndoHistory<string[]>(new FakeClock(), capacity: 3);
        for (var i = 0; i < 5; i++)
        {
            history.Record(S($"s{i}"));
        }

        Assert.Equal(S("s4"), history.Undo(S("x")));
        Assert.Equal(S("s3"), history.Undo(S("x")));
        Assert.Equal(S("s2"), history.Undo(S("x")));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void Clear_EmptiesBothSides()
    {
        var history = new UndoHistory<string[]>(new FakeClock());
        history.Record(S("a"));
        history.Undo(S("b"));

        history.Clear();

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
    }
}

public sealed class ResizeMathTests
{
    private static readonly LayoutRect Start = new(100, 100, 200, 100);

    [Fact]
    public void Right_GrowsWidth_LeftEdgeFixed()
    {
        var r = ResizeMath.Resize(Start, ResizeHandle.Right, 40, 15, 24, 24);

        Assert.Equal(new LayoutRect(100, 100, 240, 100), r);
    }

    [Fact]
    public void Left_MovesLeftEdge_RightEdgeFixed()
    {
        var r = ResizeMath.Resize(Start, ResizeHandle.Left, -30, 0, 24, 24);

        Assert.Equal(new LayoutRect(70, 100, 230, 100), r);
    }

    [Fact]
    public void TopLeft_MovesBothEdges()
    {
        var r = ResizeMath.Resize(Start, ResizeHandle.TopLeft, 20, 10, 24, 24);

        Assert.Equal(new LayoutRect(120, 110, 180, 90), r);
    }

    [Fact]
    public void BottomRight_GrowsBothAxes()
    {
        var r = ResizeMath.Resize(Start, ResizeHandle.BottomRight, 10, 30, 24, 24);

        Assert.Equal(new LayoutRect(100, 100, 210, 130), r);
    }

    [Fact]
    public void DraggingPastTheOppositeEdge_ClampsToMinimum()
    {
        var right = ResizeMath.Resize(Start, ResizeHandle.Right, -500, 0, 24, 24);
        var left = ResizeMath.Resize(Start, ResizeHandle.Left, 500, 0, 24, 24);
        var top = ResizeMath.Resize(Start, ResizeHandle.Top, 0, 500, 24, 24);

        Assert.Equal(new LayoutRect(100, 100, 24, 100), right);
        Assert.Equal(new LayoutRect(276, 100, 24, 100), left);
        Assert.Equal(new LayoutRect(100, 176, 200, 24), top);
    }

    [Fact]
    public void KeepAspect_BottomRight_ScalesUniformly()
    {
        var square = new LayoutRect(50, 50, 100, 100);

        var r = ResizeMath.Resize(square, ResizeHandle.BottomRight, 40, 10, 24, 24, keepAspect: true);

        Assert.Equal(new LayoutRect(50, 50, 140, 140), r);
    }

    [Fact]
    public void KeepAspect_TopLeft_KeepsBottomRightCornerFixed()
    {
        var square = new LayoutRect(50, 50, 100, 100);

        var r = ResizeMath.Resize(square, ResizeHandle.TopLeft, -50, -20, 24, 24, keepAspect: true);

        Assert.Equal(150, r.Right, 6);
        Assert.Equal(150, r.Bottom, 6);
        Assert.Equal(r.Width, r.Height, 6);
        Assert.Equal(150, r.Width, 6);
    }

    [Fact]
    public void KeepAspect_NeverDropsBelowMinimum()
    {
        var square = new LayoutRect(50, 50, 100, 100);

        var r = ResizeMath.Resize(square, ResizeHandle.BottomRight, -500, -500, 24, 24, keepAspect: true);

        Assert.Equal(24, r.Width, 6);
        Assert.Equal(24, r.Height, 6);
    }
}

public sealed class ResizePolicyTests
{
    [Fact]
    public void AutoHeightTypes_OnlyOfferSideGrips()
    {
        foreach (var type in new[] { ElementType.TitleArtist, ElementType.Progress, ElementType.Karaoke, ElementType.Volume })
        {
            var allowed = ResizePolicy.All.Where(h => ResizePolicy.Allows(type, h)).OrderBy(h => h).ToList();
            Assert.Equal(new[] { ResizeHandle.Left, ResizeHandle.Right }, allowed);
        }
    }

    [Fact]
    public void Cover_OnlyOffersCorners_AndKeepsAspect()
    {
        var allowed = ResizePolicy.All.Where(h => ResizePolicy.Allows(ElementType.Cover, h)).ToList();

        Assert.Equal(4, allowed.Count);
        Assert.All(allowed, h => Assert.True(h is ResizeHandle.TopLeft or ResizeHandle.TopRight or ResizeHandle.BottomLeft or ResizeHandle.BottomRight));
        Assert.True(ResizePolicy.KeepsAspect(ElementType.Cover));
        Assert.False(ResizePolicy.KeepsAspect(ElementType.Lyrics));
    }

    [Theory]
    [InlineData(ElementType.Lyrics)]
    [InlineData(ElementType.Spectrum)]
    public void FreeTypes_OfferAllEightGrips(ElementType type)
    {
        Assert.Equal(8, ResizePolicy.All.Count(h => ResizePolicy.Allows(type, h)));
    }
}
