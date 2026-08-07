using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Tests;

/// <summary>
/// The layout planner's default output must stay equivalent to the legacy
/// <c>ProgressTime.FormatTrackTime</c> text — the compatibility regression point.
/// </summary>
public sealed class ProgressLayoutTests
{
    [Fact]
    public void DefaultConfig_ProducesLegacyTextOnTop()
    {
        var plan = ProgressLayout.Plan(new ProgressConfig(), 222, 245);

        Assert.False(plan.IsPlainText);
        Assert.Equal("3:42 / 4:05", plan.TopRow);
        Assert.Null(plan.BottomRow);
        Assert.Null(plan.LeftRow);
        Assert.Null(plan.RightRow);
        Assert.Null(plan.CenterRow);
    }

    [Fact]
    public void DefaultConfig_UnknownTotal_MatchesLegacyPlaceholder()
    {
        var plan = ProgressLayout.Plan(new ProgressConfig(), 10, 0);

        Assert.Equal("0:10 / --:--", plan.TopRow);
    }

    [Fact]
    public void SameAnchorPieces_MergeIntoOneRow_JoinedWithSlash()
    {
        var config = new ProgressConfig { ShowPercent = true, PercentAnchor = PieceAnchor.Top };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.Equal("3:42 / 4:05 / 91%", plan.TopRow);
    }

    [Fact]
    public void RemainingPiece_ShowsMinusSign_OnItsOwnRow()
    {
        var config = new ProgressConfig
        {
            ShowRemainingTime = true,
            RemainingTimeAnchor = PieceAnchor.Right,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.Equal("3:42 / 4:05", plan.TopRow);
        Assert.Equal("-0:23", plan.RightRow);
    }

    [Fact]
    public void LeftAndRightPieces_GetIndependentRows()
    {
        var config = new ProgressConfig
        {
            ElapsedTimeAnchor = PieceAnchor.Left,
            ShowRemainingTime = true,
            RemainingTimeAnchor = PieceAnchor.Right,
            ShowTotalTime = false,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.Equal("3:42", plan.LeftRow);
        Assert.Equal("-0:23", plan.RightRow);
        Assert.Null(plan.TopRow);
    }

    [Fact]
    public void BarHidden_MergesAllVisiblePiecesIntoSingleRow_IgnoringAnchors()
    {
        var config = new ProgressConfig
        {
            ShowProgressBar = false,
            TotalTimeAnchor = PieceAnchor.Right,
            ShowRemainingTime = true,
            RemainingTimeAnchor = PieceAnchor.Left,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.True(plan.IsPlainText);
        Assert.Equal("3:42 / -0:23 / 4:05", plan.PlainTextRow);
        Assert.Null(plan.TopRow);
        Assert.Null(plan.LeftRow);
        Assert.Null(plan.RightRow);
    }

    [Fact]
    public void NoneStyle_MergesAllVisiblePiecesIntoSingleRow_IgnoringAnchors()
    {
        var config = new ProgressConfig
        {
            Style = RatioDisplayStyle.None,
            ShowProgressBar = true,
            TotalTimeAnchor = PieceAnchor.Right,
            ShowRemainingTime = true,
            RemainingTimeAnchor = PieceAnchor.Left,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.True(plan.IsPlainText);
        Assert.Equal("3:42 / -0:23 / 4:05", plan.PlainTextRow);
        Assert.Null(plan.TopRow);
        Assert.Null(plan.LeftRow);
        Assert.Null(plan.RightRow);
    }

    [Fact]
    public void BarHidden_AllPiecesHidden_ProducesNoRow()
    {
        var config = new ProgressConfig
        {
            ShowProgressBar = false,
            ShowElapsedTime = false,
            ShowTotalTime = false,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.True(plan.IsPlainText);
        Assert.Null(plan.PlainTextRow);
    }

    [Fact]
    public void AllPiecesHidden_BarShown_ProducesNoRows()
    {
        var config = new ProgressConfig { ShowElapsedTime = false, ShowTotalTime = false };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.False(plan.IsPlainText);
        Assert.Null(plan.TopRow);
        Assert.Null(plan.BottomRow);
        Assert.Null(plan.LeftRow);
        Assert.Null(plan.RightRow);
        Assert.Null(plan.CenterRow);
    }

    [Fact]
    public void CenterAnchor_RingStyle_RendersCenterRow()
    {
        var config = new ProgressConfig
        {
            Style = RatioDisplayStyle.Ring,
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Center,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.Equal("91%", plan.CenterRow);
        Assert.Equal("3:42 / 4:05", plan.TopRow);
    }

    [Fact]
    public void CenterAnchor_BarStyle_FallsBackToTopRow()
    {
        var config = new ProgressConfig
        {
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Center,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.Null(plan.CenterRow);
        Assert.Equal("3:42 / 4:05 / 91%", plan.TopRow);
    }

    [Fact]
    public void BarHidden_RingStyle_StillPlansAnchoredRows()
    {
        var config = new ProgressConfig
        {
            Style = RatioDisplayStyle.Ring,
            ShowProgressBar = false,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.False(plan.IsPlainText);
        Assert.Equal("3:42 / 4:05", plan.TopRow);
    }

    [Fact]
    public void WavyStyle_PlansLikeBar()
    {
        var config = new ProgressConfig
        {
            Style = RatioDisplayStyle.Wavy,
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Center,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.False(plan.IsPlainText);
        Assert.Equal("3:42 / 4:05 / 91%", plan.TopRow);
        Assert.Null(plan.CenterRow);
    }

    [Fact]
    public void BottomAndTopPieces_RenderInTheirOwnRows()
    {
        var config = new ProgressConfig
        {
            ShowTotalTime = false,
            ShowRemainingTime = true,
            RemainingTimeAnchor = PieceAnchor.Bottom,
            ShowPercent = true,
            PercentAnchor = PieceAnchor.Bottom,
        };
        var plan = ProgressLayout.Plan(config, 222, 245);

        Assert.Equal("3:42", plan.TopRow);
        Assert.Equal("-0:23 / 91%", plan.BottomRow);
    }
}
