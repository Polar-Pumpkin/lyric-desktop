using LyricOverlay.Core;

namespace LyricOverlay.Core.Tests;

public sealed class SnapMathTests
{
    [Fact]
    public void NothingWithinThreshold_NoSnapNoGuide()
    {
        var result = SnapMath.Snap(new[] { 100.0, 200.0, 300.0 }, new[] { 0.0, 500.0 }, 8);

        Assert.Equal(0, result.Delta);
        Assert.Null(result.GuideLine);
    }

    [Fact]
    public void SnapsToNearestCandidate_ReturnsDeltaAndGuide()
    {
        var result = SnapMath.Snap(new[] { 10.0, 300.0, 600.0 }, new[] { 0.0, 304.0, 500.0 }, 8);

        Assert.Equal(4, result.Delta, 4);
        Assert.Equal(304, result.GuideLine!.Value, 4);
    }

    [Fact]
    public void PicksClosestOwnPoint()
    {
        var result = SnapMath.Snap(new[] { 197.0, 1990.0 }, new[] { 200.0, 1980.0 }, 8);

        Assert.Equal(3, result.Delta, 4);
        Assert.Equal(200, result.GuideLine!.Value, 4);
    }

    [Fact]
    public void ExactMatch_ZeroDeltaWithGuide()
    {
        var result = SnapMath.Snap(new[] { 250.0 }, new[] { 250.0 }, 8);

        Assert.Equal(0, result.Delta);
        Assert.Equal(250, result.GuideLine!.Value, 4);
    }

    [Fact]
    public void EmptyCandidates_NoSnap()
    {
        var result = SnapMath.Snap(new[] { 100.0 }, Array.Empty<double>(), 8);

        Assert.Equal(0, result.Delta);
        Assert.Null(result.GuideLine);
    }
}
