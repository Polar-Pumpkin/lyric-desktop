using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Tests.V3;

public class EditorHitTestTests
{
    private static readonly LayoutRect Box = new(100, 100, 200, 100);

    [Fact]
    public void HandlePoints_ListsEightHandlesInPolicyOrder()
    {
        var points = EditorHitTest.HandlePoints(Box);

        Assert.Equal(ResizePolicy.All, points.Select(p => p.Handle).ToArray());
        Assert.Equal((ResizeHandle.TopLeft, 100d, 100d), points[0]);
        Assert.Equal((ResizeHandle.Right, 300d, 150d), points[3]);
        Assert.Equal((ResizeHandle.Bottom, 200d, 200d), points[5]);
    }

    [Fact]
    public void HandleAt_WithinRadius_ReturnsHandle()
    {
        Assert.Equal(ResizeHandle.BottomRight, EditorHitTest.HandleAt(Box, 304, 196, 8, _ => true));
        Assert.Equal(ResizeHandle.Top, EditorHitTest.HandleAt(Box, 200, 95, 8, _ => true));
    }

    [Fact]
    public void HandleAt_OutsideRadius_ReturnsNone()
    {
        Assert.Equal(ResizeHandle.None, EditorHitTest.HandleAt(Box, 200, 150, 8, _ => true));
    }

    [Fact]
    public void HandleAt_SkipsDisallowedHandles()
    {
        var onlyCorners = (ResizeHandle h) => ResizePolicy.Allows(ElementType.Cover, h);

        Assert.Equal(ResizeHandle.None, EditorHitTest.HandleAt(Box, 200, 100, 8, onlyCorners));
        Assert.Equal(ResizeHandle.TopLeft, EditorHitTest.HandleAt(Box, 100, 100, 8, onlyCorners));
    }

    [Fact]
    public void HandleAt_OnSmallBox_PrefersNearestHandle()
    {
        var tiny = new LayoutRect(0, 0, 10, 10);

        Assert.Equal(ResizeHandle.TopLeft, EditorHitTest.HandleAt(tiny, 1, 1, 8, _ => true));
        Assert.Equal(ResizeHandle.BottomRight, EditorHitTest.HandleAt(tiny, 9, 9, 8, _ => true));
    }

    [Fact]
    public void ElementAt_ReturnsTopmostContainingTarget()
    {
        var targets = new[]
        {
            new HitTarget("back", new LayoutRect(0, 0, 100, 100)),
            new HitTarget("front", new LayoutRect(50, 50, 100, 100)),
        };

        Assert.Equal("front", EditorHitTest.ElementAt(targets, 75, 75));
        Assert.Equal("back", EditorHitTest.ElementAt(targets, 10, 10));
        Assert.Null(EditorHitTest.ElementAt(targets, 500, 500));
    }

    [Fact]
    public void InMarquee_ReturnsOverlappingTargetsOnly()
    {
        var targets = new[]
        {
            new HitTarget("a", new LayoutRect(0, 0, 50, 50)),
            new HitTarget("b", new LayoutRect(200, 200, 50, 50)),
            new HitTarget("c", new LayoutRect(40, 40, 50, 50)),
        };

        var hit = EditorHitTest.InMarquee(targets, new LayoutRect(30, 30, 40, 40));

        Assert.Equal(new[] { "a", "c" }, hit);
    }

    [Fact]
    public void InMarquee_TouchingEdgesDoNotCount()
    {
        var targets = new[] { new HitTarget("a", new LayoutRect(0, 0, 50, 50)) };

        Assert.Empty(EditorHitTest.InMarquee(targets, new LayoutRect(50, 0, 20, 20)));
    }

    [Fact]
    public void Span_NormalizesDragDirection()
    {
        Assert.Equal(new LayoutRect(10, 20, 30, 40), EditorHitTest.Span(40, 60, 10, 20));
        Assert.Equal(new LayoutRect(10, 20, 30, 40), EditorHitTest.Span(10, 20, 40, 60));
    }

    [Fact]
    public void Union_CoversAllRects()
    {
        var union = EditorHitTest.Union(new[] { new LayoutRect(0, 0, 10, 10), new LayoutRect(20, 30, 10, 10) });

        Assert.Equal(new LayoutRect(0, 0, 30, 40), union);
    }

    [Fact]
    public void Union_OfNothing_IsEmpty()
    {
        Assert.Equal(new LayoutRect(0, 0, 0, 0), EditorHitTest.Union(Array.Empty<LayoutRect>()));
    }
}
