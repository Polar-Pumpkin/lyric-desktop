using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

/// <summary>
/// Drives the grip-resize gesture the way OverlayVisual does across a real drag:
/// Start freezes the drag-start state once, then every mouse-move feeds Update the
/// pointer delta accumulated from the drag start (grip already applied). Size and
/// returned position must track the pointer — final = start + final delta — no matter
/// how many events fired along the way. Anything super-linear is the "overly sensitive
/// / super-amplified resize" symptom.
/// </summary>
public sealed class ResizeGestureProtocolTests
{
    private static List<(double Dw, double Dh)> CumulativeMoves(double totalDw, double totalDh, int events)
        => Enumerable.Range(1, events)
            .Select(i => (totalDw * i / events, totalDh * i / events))
            .ToList();

    private static ((double X, double Y) Position, TConfig Config) Drag<TConfig>(
        TConfig config,
        ResizeHandle handle,
        double totalDw,
        double totalDh,
        int events,
        bool anchorsToAlignment = false,
        double anchorFraction = 0.5,
        double originX = 100,
        double originY = 100,
        double referenceHeight = 0,
        double referenceWidth = 0)
        where TConfig : ElementConfig
    {
        var gesture = new ElementResizeGesture();
        gesture.Start(
            config, handle, anchorsToAlignment, anchorFraction,
            originX, originY, referenceHeight, referenceWidth);
        var position = (originX, originY);
        foreach (var (dw, dh) in CumulativeMoves(totalDw, totalDh, events))
        {
            position = gesture.Update(config, dw, dh);
        }

        return (position, config);
    }

    [Fact]
    public void Cover_BottomRight_60EventDrag_GrowsExactlyByPointerDelta()
    {
        var (_, config) = Drag(
            new CoverConfig { Width = 220, Height = 220 },
            ResizeHandle.BottomRight, totalDw: 60, totalDh: 60, events: 60,
            referenceHeight: 220);

        Assert.Equal(280, config.Width, 4);
        Assert.Equal(280, config.Height, 4);
    }

    [Fact]
    public void Cover_TopLeft_2EventDrag_MinimalRepro_TracksPointer()
    {
        // Minimal repro of the old compounding: event 1 applied +2, event 2 re-applied
        // the accumulated +4 on top of the already-mutated size (226 instead of 224).
        var (position, config) = Drag(
            new CoverConfig { Width = 220, Height = 220 },
            ResizeHandle.BottomRight, totalDw: 4, totalDh: 0, events: 2,
            referenceHeight: 220);

        Assert.Equal(224, config.Width, 4);
        Assert.Equal((100, 100), position);
    }

    [Fact]
    public void Cover_TopLeft_3EventDrag_ShrinksExactlyByPointerDelta_AndShiftsByTotal()
    {
        var (position, config) = Drag(
            new CoverConfig { Width = 220, Height = 220 },
            ResizeHandle.TopLeft, totalDw: -30, totalDh: -30, events: 3,
            referenceHeight: 220);

        Assert.Equal(190, config.Width, 4);
        Assert.Equal(190, config.Height, 4);
        Assert.Equal((130, 130), position);
    }

    [Fact]
    public void Karaoke_10EventHeightDrag_FontScalesProportionallyOnce()
    {
        var (_, config) = Drag(
            new KaraokeLineConfig { MaxWidth = 800, FontSize = 28 },
            ResizeHandle.BottomRight, totalDw: 50, totalDh: 50, events: 10,
            referenceHeight: 100);

        Assert.Equal(42, config.FontSize, 4);
        Assert.Equal(850, config.MaxWidth, 4);
    }

    [Fact]
    public void TitleArtist_RightAligned_RightCornerDrag_EdgeFollowsPointer_NoDrift()
    {
        var (position, config) = Drag(
            new TitleArtistConfig { FontSize = 28, Width = 800 },
            ResizeHandle.BottomRight, totalDw: 100, totalDh: 0, events: 20,
            anchorsToAlignment: true, anchorFraction: 1,
            referenceHeight: 40);

        Assert.Equal(900, config.Width, 4);
        Assert.Equal(200, position.X, 4);
        Assert.Equal(100, position.Y, 4);
    }

    [Fact]
    public void TitleArtist_CenterAligned_LeftCornerDrag_WidensByTwiceDelta_CenterStays()
    {
        var (position, config) = Drag(
            new TitleArtistConfig { FontSize = 28, Width = 800 },
            ResizeHandle.TopLeft, totalDw: -40, totalDh: 0, events: 10,
            anchorsToAlignment: true, anchorFraction: 0.5,
            referenceHeight: 40);

        Assert.Equal(720, config.Width, 4);
        Assert.Equal(100, position.X, 4);
    }

    [Fact]
    public void Cover_RepeatedEvents_AtClampBound_StayClamped()
    {
        var (_, config) = Drag(
            new CoverConfig { Width = 100, Height = 100 },
            ResizeHandle.BottomRight, totalDw: 100000, totalDh: 100000, events: 50,
            referenceHeight: 100);

        Assert.Equal(ElementResizePolicy.MaxCoverSize, config.Width);
        Assert.Equal(ElementResizePolicy.MaxCoverSize, config.Height);
    }

    [Fact]
    public void Cover_RightEdge_60EventDrag_WidthTracksPointer_HeightUntouched()
    {
        var (_, config) = Drag(
            new CoverConfig { Width = 220, Height = 220 },
            ResizeHandle.Right, totalDw: 60, totalDh: 0, events: 60,
            referenceHeight: 220);

        Assert.Equal(280, config.Width, 4);
        Assert.Equal(220, config.Height, 4);
    }

    [Fact]
    public void Cover_BottomEdge_MultiEventDrag_HeightTracksPointerOnly()
    {
        var (position, config) = Drag(
            new CoverConfig { Width = 220, Height = 220 },
            ResizeHandle.Bottom, totalDw: 0, totalDh: 30, events: 5,
            referenceHeight: 220);

        Assert.Equal(250, config.Height, 4);
        Assert.Equal(220, config.Width, 4);
        Assert.Equal((100, 100), position);
    }

    [Fact]
    public void TitleArtist_CenterAligned_RightEdge_WidensByTwiceDelta_CenterStays()
    {
        var (position, config) = Drag(
            new TitleArtistConfig { FontSize = 28, Width = 800 },
            ResizeHandle.Right, totalDw: 40, totalDh: 0, events: 10,
            anchorsToAlignment: true, anchorFraction: 0.5,
            referenceHeight: 40);

        Assert.Equal(880, config.Width, 4);
        Assert.Equal(100, position.X, 4);
    }
}
