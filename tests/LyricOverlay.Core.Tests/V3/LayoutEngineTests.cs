using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Tests.V3;

public sealed class SnappingTests
{
    [Fact]
    public void NothingWithinThreshold_NoSnapNoGuide()
    {
        var result = Snapping.Snap(new[] { 100.0, 200.0, 300.0 }, new[] { 0.0, 500.0 }, 8);
        Assert.Equal(0, result.Delta);
        Assert.Null(result.GuideLine);
    }

    [Fact]
    public void SnapsToNearestCandidate_ReturnsDeltaAndGuide()
    {
        var result = Snapping.Snap(new[] { 10.0, 300.0, 600.0 }, new[] { 0.0, 304.0, 500.0 }, 8);
        Assert.Equal(4, result.Delta, 4);
        Assert.Equal(304, result.GuideLine!.Value, 4);
    }

    [Fact]
    public void PicksClosestOwnPoint()
    {
        var result = Snapping.Snap(new[] { 197.0, 1990.0 }, new[] { 200.0, 1980.0 }, 8);
        Assert.Equal(3, result.Delta, 4);
        Assert.Equal(200, result.GuideLine!.Value, 4);
    }

    [Fact]
    public void ExactMatch_ZeroDeltaWithGuide()
    {
        var result = Snapping.Snap(new[] { 250.0 }, new[] { 250.0 }, 8);
        Assert.Equal(0, result.Delta);
        Assert.Equal(250, result.GuideLine!.Value, 4);
    }

    [Fact]
    public void EmptyCandidates_NoSnap()
    {
        var result = Snapping.Snap(new[] { 100.0 }, Array.Empty<double>(), 8);
        Assert.Equal(0, result.Delta);
        Assert.Null(result.GuideLine);
    }

    [Fact]
    public void SnapRect_SnapsCenterToCanvasCenterAndEdgeToOtherElement()
    {
        var moving = new LayoutRect(453, 205, 100, 50);       // center x 503 → canvas center 500
        var other = new LayoutRect(0, 0, 300, 200);           // bottom 200 ← moving top 205

        var outcome = Snapping.SnapRect(moving, 1000, 800, new[] { other });

        Assert.Equal(-3, outcome.DeltaX, 6);
        Assert.Equal(500, outcome.GuideX!.Value, 6);
        Assert.Equal(-5, outcome.DeltaY, 6);
        Assert.Equal(200, outcome.GuideY!.Value, 6);
    }
}

public sealed class LayoutPlacementTests
{
    [Theory]
    [InlineData(Anchor.TopLeft)]
    [InlineData(Anchor.Bottom)]
    [InlineData(Anchor.BottomRight)]
    [InlineData(Anchor.Center)]
    public void ResolutionAndScaleChange_KeepsRelativePosition(Anchor anchor)
    {
        const double designHeight = 1040;
        var frame = new Frame { Anchor = anchor, OffsetX = 0.03, OffsetY = -0.05, Width = 400, Height = 100 };

        foreach (var (cw, ch) in new[] { (1920.0, 1040.0), (2560.0, 1400.0), (1280.0, 680.0), (3840.0, 2080.0) })
        {
            var scale = LayoutScale.For(ch, designHeight);
            var rect = LayoutScale.Place(frame, frame.Width * scale, frame.Height * scale, cw, ch);
            var (fx, fy) = FrameMath.Fractions(anchor);

            // The anchor point of the element sits at the same fraction of the canvas plus the same normalized offset.
            Assert.Equal(fx + frame.OffsetX, (rect.Left + fx * rect.Width) / cw, 9);
            Assert.Equal(fy + frame.OffsetY, (rect.Top + fy * rect.Height) / ch, 9);
            Assert.Equal(400.0 / designHeight, rect.Width / ch, 9);
        }
    }

    [Fact]
    public void Scale_DegenerateInputs_IsOne()
    {
        Assert.Equal(1, LayoutScale.For(0, 1040));
        Assert.Equal(1, LayoutScale.For(1040, 0));
        Assert.Equal(1.5, LayoutScale.For(1560, 1040), 9);
    }
}

public sealed class DisplaySelectionTests
{
    private static readonly DisplayInfo Primary = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1080), new(0, 0, 1920, 1040), true);
    private static readonly DisplayInfo Second = new(@"\\.\DISPLAY2", new(1920, 0, 2560, 1440), new(1920, 0, 2560, 1400), false);

    private static readonly DisplayPolicy BySecond = new() { Mode = DisplayMode.ByDeviceName, DeviceName = @"\\.\display2" };

    [Fact]
    public void Primary_PicksPrimary()
        => Assert.Same(Primary, DisplaySelector.Select(new[] { Second, Primary }, new DisplayPolicy()));

    [Fact]
    public void ByDeviceName_CaseInsensitive()
        => Assert.Same(Second, DisplaySelector.Select(new[] { Primary, Second }, BySecond));

    [Fact]
    public void Disconnect_FallsBackToPrimary_ReconnectReturns()
    {
        var tracker = new DisplayTracker();

        Assert.True(tracker.Update(new[] { Primary, Second }, BySecond));
        Assert.Same(Second, tracker.Current);

        Assert.True(tracker.Update(new[] { Primary }, BySecond));
        Assert.Same(Primary, tracker.Current);

        Assert.True(tracker.Update(new[] { Primary, Second }, BySecond));
        Assert.Same(Second, tracker.Current);

        Assert.False(tracker.Update(new[] { Primary, Second }, BySecond));
    }

    [Fact]
    public void FollowCursorAtStart_RemembersStartMonitor()
    {
        var policy = new DisplayPolicy { Mode = DisplayMode.FollowCursorAtStart };
        var tracker = new DisplayTracker();

        tracker.Update(new[] { Primary, Second }, policy, (2000, 100));
        Assert.Same(Second, tracker.Current);

        tracker.Update(new[] { Primary, Second }, policy, (10, 10));   // cursor moved: no change
        Assert.Same(Second, tracker.Current);

        tracker.Update(new[] { Primary }, policy, (10, 10));           // disconnected → primary
        Assert.Same(Primary, tracker.Current);

        tracker.Update(new[] { Primary, Second }, policy, (10, 10));   // reconnect → back
        Assert.Same(Second, tracker.Current);
    }

    [Fact]
    public void WorkAreaChange_ReportsChanged()
    {
        var tracker = new DisplayTracker();
        tracker.Update(new[] { Primary }, new DisplayPolicy());
        var resized = Primary with { WorkArea = new(0, 0, 1920, 1000) };
        Assert.True(tracker.Update(new[] { resized }, new DisplayPolicy()));
    }

    [Fact]
    public void NoDisplays_ReturnsNull()
        => Assert.Null(DisplaySelector.Select(Array.Empty<DisplayInfo>(), new DisplayPolicy()));
}
