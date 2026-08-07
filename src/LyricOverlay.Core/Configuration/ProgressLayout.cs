using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Pure layout planning for the progress element: gathers the visible time pieces (in merge
/// order: elapsed, remaining, total, percent) and delegates to the shared
/// <see cref="RatioDisplayLayout"/> planner. The WPF renderer only consumes the result; the
/// default configuration produces exactly the legacy "3:42 / 4:05" text.
/// </summary>
public static class ProgressLayout
{
    public static RatioLayoutPlan Plan(ProgressConfig config, double positionSeconds, double durationSeconds)
    {
        var pieces = new List<(PieceAnchor Anchor, string Text)>();
        AddPiece(pieces, config.ShowElapsedTime, config.ElapsedTimeAnchor, ProgressTime.FormatSeconds(positionSeconds));
        AddPiece(pieces, config.ShowRemainingTime, config.RemainingTimeAnchor, ProgressTime.FormatRemaining(positionSeconds, durationSeconds));
        AddPiece(pieces, config.ShowTotalTime, config.TotalTimeAnchor, ProgressTime.FormatTotalTime(durationSeconds));
        AddPiece(pieces, config.ShowPercent, config.PercentAnchor, ProgressTime.FormatPercent(positionSeconds, durationSeconds));

        var isRing = config.Style == RatioDisplayStyle.Ring;
        var isPlainText = config.Style == RatioDisplayStyle.None || (!isRing && !config.ShowProgressBar);
        return RatioDisplayLayout.Plan(isPlainText, isRing, pieces, " / ");
    }

    private static void AddPiece(List<(PieceAnchor Anchor, string Text)> pieces, bool visible, PieceAnchor anchor, string text)
    {
        if (visible)
        {
            pieces.Add((anchor, text));
        }
    }
}
