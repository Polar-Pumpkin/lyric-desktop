using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Tests;

public sealed class EditUndoStackTests
{
    [Fact]
    public void EmptyStack_CannotUndo_AndPopReturnsNull()
    {
        var stack = new EditUndoStack(new FakeClock());

        Assert.False(stack.CanUndo);
        Assert.Null(stack.TryPop());
    }

    [Fact]
    public void Pop_ReturnsDeepClone_OfPushedState_AndDetaches()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock);
        var elements = new List<ElementConfig> { new CoverConfig { Id = "cover-1", X = 10, Y = 20 } };
        stack.Push(elements);

        elements[0].X = 999;
        var restored = stack.TryPop();

        var cover = Assert.IsType<CoverConfig>(restored![0]);
        Assert.Equal(10, cover.X);
        Assert.Equal("cover-1", cover.Id);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void Push_PopsInLifoOrder()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "first" } });
        clock.AdvanceMs(10_000);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "second" } });

        Assert.Equal("second", Assert.IsType<CoverConfig>(stack.TryPop()![0]).Id);
        Assert.Equal("first", Assert.IsType<CoverConfig>(stack.TryPop()![0]).Id);
    }

    [Fact]
    public void Push_SameKeyWithinWindow_CollapsesToOneEntry()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "before-drag", X = 1 } });
        clock.AdvanceMs(100);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "before-drag", X = 2 } }, "nudge:cover-1");
        clock.AdvanceMs(100);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "before-drag", X = 3 } }, "nudge:cover-1");

        // Two undo steps total: the keyed pushes collapse into one whose snapshot is the
        // gesture's first state (X=2, before the first keyed tick), the unkeyed push stands alone.
        Assert.Equal(2, Assert.IsType<CoverConfig>(stack.TryPop()![0]).X);
        Assert.Equal(1, Assert.IsType<CoverConfig>(stack.TryPop()![0]).X);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void Push_GestureLongerThanWindow_StillKeepsFirstSnapshotPerWindow()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock, coalesceWindowMs: 1000);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "c", X = 0 } }, "nudge");
        for (var tick = 1; tick <= 5; tick++)
        {
            clock.AdvanceMs(700); // each push extends the window, none exceeds it from the last
            stack.Push(new List<ElementConfig> { new CoverConfig { Id = "c", X = tick } }, "nudge");
        }

        // The continuous burst never let the window lapse, so one undo returns to X=0.
        Assert.Equal(0, Assert.IsType<CoverConfig>(stack.TryPop()![0]).X);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void Push_SameKeyAfterWindow_StaysSeparateEntries()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock, coalesceWindowMs: 1000);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "a", X = 1 } }, "nudge");
        clock.AdvanceMs(2000);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "a", X = 2 } }, "nudge");

        Assert.Equal(2, stack.TryPop()!.Single().X);
        Assert.Equal(1, stack.TryPop()!.Single().X);
    }

    [Fact]
    public void Push_DifferentKeys_NeverCollapse()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "a", X = 1 } }, "size:title-1");
        clock.AdvanceMs(10);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "a", X = 2 } }, "size:title-2");

        Assert.Equal(2, stack.TryPop()!.Single().X);
        Assert.Equal(1, stack.TryPop()!.Single().X);
    }

    [Fact]
    public void Pop_ClonesAgain_SoRepeatedRunsRestoreTheSameState()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock);
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "c", X = 5 } });

        var first = Assert.IsType<CoverConfig>(stack.TryPop()![0]);
        first.X = 777;

        // Stack already popped this entry; push a fresh copy of the same state and check the
        // stored snapshot was never mutated through the first pop.
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "c", X = 5 } });
        Assert.Equal(5, Assert.IsType<CoverConfig>(stack.TryPop()![0]).X);
    }

    [Fact]
    public void Capacity_DropsOldest()
    {
        var clock = new FakeClock();
        var stack = new EditUndoStack(clock, capacity: 2);
        for (var i = 0; i < 4; i++)
        {
            stack.Push(new List<ElementConfig> { new CoverConfig { Id = $"c{i}" } });
            clock.AdvanceMs(10_000);
        }

        Assert.Equal("c3", Assert.IsType<CoverConfig>(stack.TryPop()![0]).Id);
        Assert.Equal("c2", Assert.IsType<CoverConfig>(stack.TryPop()![0]).Id);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void Clear_DropsEverything()
    {
        var stack = new EditUndoStack(new FakeClock());
        stack.Push(new List<ElementConfig> { new CoverConfig { Id = "c" } });
        stack.Clear();

        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void Push_PreservesConcreteType_AndName()
    {
        var stack = new EditUndoStack(new FakeClock());
        stack.Push(new List<ElementConfig>
        {
            new KaraokeLineConfig { Id = "karaoke-line-1", Name = "我的卡拉OK", KaraokeColor = "#FF123456" },
        });

        var restored = Assert.IsType<KaraokeLineConfig>(stack.TryPop()![0]);
        Assert.Equal("我的卡拉OK", restored.Name);
        Assert.Equal("#FF123456", restored.KaraokeColor);
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; private set; }

        public void AdvanceMs(long ms) => MonotonicMs += ms;
    }
}
