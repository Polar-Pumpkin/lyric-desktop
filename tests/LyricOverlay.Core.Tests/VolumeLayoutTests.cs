using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.Core.Tests;

/// <summary>
/// Volume piece planning: default anchors (icon left, percent top), side-by-side merge with
/// no separator, none-style centered merge, and the ring center anchor.
/// </summary>
public sealed class VolumeLayoutTests
{
    private static readonly VolumeState LoudState = new(0.87, false);
    private static readonly VolumeState MutedState = new(0.87, true);

    private static VolumeDisplayState Display(VolumeState state) => VolumeStatus.Calculate(state);

    private static string Glyph(VolumeState state) => Display(state).IconGlyph;

    private static readonly VolumeDisplayState Loud = Display(LoudState);

    [Fact]
    public void DefaultConfig_IconLeft_PercentTop()
    {
        var plan = VolumeLayout.Plan(new VolumeConfig(), Loud);

        Assert.False(plan.IsPlainText);
        Assert.Equal(Glyph(LoudState), plan.LeftRow);
        Assert.Equal("87%", plan.TopRow);
        Assert.Null(plan.BottomRow);
        Assert.Null(plan.RightRow);
        Assert.Null(plan.CenterRow);
    }

    [Fact]
    public void SameAnchorPieces_MergeSideBySide_NoSeparator()
    {
        var config = new VolumeConfig { ShowIcon = true, IconAnchor = PieceAnchor.Top, ShowPercent = true, PercentAnchor = PieceAnchor.Top };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.Equal($"{Glyph(LoudState)}87%", plan.TopRow);
    }

    [Fact]
    public void IconAndPercent_IndependentRows_WhenAnchorsDiffer()
    {
        var config = new VolumeConfig
        {
            ShowIcon = true,
            IconAnchor = PieceAnchor.Left,
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Right,
        };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.Equal(Glyph(LoudState), plan.LeftRow);
        Assert.Equal("87%", plan.RightRow);
        Assert.Null(plan.TopRow);
    }

    [Fact]
    public void IconHidden_RendersPercentAlone()
    {
        var config = new VolumeConfig { ShowIcon = false };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.Null(plan.LeftRow);
        Assert.Equal("87%", plan.TopRow);
    }

    [Fact]
    public void PercentHidden_RendersIconAlone()
    {
        var config = new VolumeConfig { ShowPercent = false };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.Equal(Glyph(LoudState), plan.LeftRow);
        Assert.Null(plan.TopRow);
    }

    [Fact]
    public void NoneStyle_MergesBothPiecesIntoSingleCenteredRow_IgnoringAnchors()
    {
        var config = new VolumeConfig
        {
            Style = RatioDisplayStyle.None,
            IconAnchor = PieceAnchor.Bottom,
            PercentAnchor = PieceAnchor.Right,
        };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.True(plan.IsPlainText);
        Assert.Equal($"{Glyph(LoudState)}87%", plan.PlainTextRow);
        Assert.Null(plan.TopRow);
        Assert.Null(plan.BottomRow);
        Assert.Null(plan.RightRow);
    }

    [Fact]
    public void NoneStyle_AllPiecesHidden_ProducesNoRow()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.None, ShowIcon = false, ShowPercent = false };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.True(plan.IsPlainText);
        Assert.Null(plan.PlainTextRow);
    }

    [Fact]
    public void CenterAnchor_RingStyle_RendersCenterRow()
    {
        var config = new VolumeConfig
        {
            Style = RatioDisplayStyle.Ring,
            IconAnchor = PieceAnchor.Center,
            PercentAnchor = PieceAnchor.Center,
        };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.Equal($"{Glyph(LoudState)}87%", plan.CenterRow);
        Assert.Null(plan.TopRow);
    }

    [Fact]
    public void CenterAnchor_BarStyle_FallsBackToTopRow()
    {
        var config = new VolumeConfig
        {
            IconAnchor = PieceAnchor.Center,
            PercentAnchor = PieceAnchor.Center,
        };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.Null(plan.CenterRow);
        Assert.Equal($"{Glyph(LoudState)}87%", plan.TopRow);
    }

    [Fact]
    public void Muted_IconShowsMuteGlyph_PercentKeepsLevel()
    {
        var plan = VolumeLayout.Plan(new VolumeConfig(), Display(MutedState));

        Assert.Equal(VolumeStatus.MutedGlyph, plan.LeftRow);
        Assert.Equal("87%", plan.TopRow);
    }

    [Fact]
    public void WavyStyle_PlansLikeBar()
    {
        var config = new VolumeConfig { Style = RatioDisplayStyle.Wavy };
        var plan = VolumeLayout.Plan(config, Loud);

        Assert.False(plan.IsPlainText);
        Assert.Equal(Glyph(LoudState), plan.LeftRow);
        Assert.Equal("87%", plan.TopRow);
    }
}
