using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Which of the four progress time pieces is being planned; also the merge order inside a
/// row: elapsed, remaining, total, percent.
/// </summary>
public enum ProgressPiece
{
    Elapsed,
    Remaining,
    Total,
    Percent,
}

/// <summary>
/// One frame of the progress element's text layout: the merged row per anchor (null when
/// nothing sits there), or a single plain row when the bar is hidden in bar style.
/// </summary>
public sealed class ProgressLayoutPlan
{
    public ProgressLayoutPlan(
        bool isPlainText,
        string? plainTextRow,
        string? topRow,
        string? bottomRow,
        string? leftRow,
        string? rightRow,
        string? centerRow)
    {
        IsPlainText = isPlainText;
        PlainTextRow = plainTextRow;
        TopRow = topRow;
        BottomRow = bottomRow;
        LeftRow = leftRow;
        RightRow = rightRow;
        CenterRow = centerRow;
    }

    /// <summary>Whether the bar is hidden in bar style, so all pieces merge into one centered row.</summary>
    public bool IsPlainText { get; }

    /// <summary>Merged single row when the bar is hidden in bar style; every anchor is ignored.</summary>
    public string? PlainTextRow { get; }

    public string? TopRow { get; }

    public string? BottomRow { get; }

    public string? LeftRow { get; }

    public string? RightRow { get; }

    public string? CenterRow { get; }
}

/// <summary>
/// Pure layout planning for the progress element: groups the visible time pieces by their
/// anchor, merges same-anchor pieces into one row joined with " / ", applies the plain-text
/// degradation (bar hidden in bar style) and folds anchors the current style cannot express
/// (center in bar style joins the top row). The WPF renderer only consumes the result; the
/// default configuration produces exactly the legacy "3:42 / 4:05" text.
/// </summary>
public static class ProgressLayout
{
    public static ProgressLayoutPlan Plan(ProgressConfig config, double positionSeconds, double durationSeconds)
    {
        var pieces = new List<(ProgressPiece Kind, string Text)>();
        AddPiece(pieces, ProgressPiece.Elapsed, config.ShowElapsedTime, ProgressTime.FormatSeconds(positionSeconds));
        AddPiece(pieces, ProgressPiece.Remaining, config.ShowRemainingTime, ProgressTime.FormatRemaining(positionSeconds, durationSeconds));
        AddPiece(pieces, ProgressPiece.Total, config.ShowTotalTime, ProgressTime.FormatTotalTime(durationSeconds));
        AddPiece(pieces, ProgressPiece.Percent, config.ShowPercent, ProgressTime.FormatPercent(positionSeconds, durationSeconds));

        var isRing = config.Style == ProgressStyle.Ring;
        var isPlainText = config.Style == ProgressStyle.None || (!isRing && !config.ShowProgressBar);
        if (isPlainText)
        {
            return new ProgressLayoutPlan(
                isPlainText: true,
                plainTextRow: pieces.Count > 0 ? string.Join(" / ", pieces.Select(piece => piece.Text)) : null,
                topRow: null, bottomRow: null, leftRow: null, rightRow: null, centerRow: null);
        }

        var top = new List<string>();
        var bottom = new List<string>();
        var left = new List<string>();
        var right = new List<string>();
        var center = new List<string>();
        foreach (var (kind, text) in pieces)
        {
            switch (AnchorOf(config, kind, isRing))
            {
                case PieceAnchor.Top:
                    top.Add(text);
                    break;
                case PieceAnchor.Bottom:
                    bottom.Add(text);
                    break;
                case PieceAnchor.Left:
                    left.Add(text);
                    break;
                case PieceAnchor.Right:
                    right.Add(text);
                    break;
                case PieceAnchor.Center:
                    center.Add(text);
                    break;
            }
        }

        return new ProgressLayoutPlan(
            isPlainText: false,
            plainTextRow: null,
            topRow: Join(top),
            bottomRow: Join(bottom),
            leftRow: Join(left),
            rightRow: Join(right),
            centerRow: Join(center));
    }

    private static void AddPiece(List<(ProgressPiece Kind, string Text)> pieces, ProgressPiece kind, bool visible, string text)
    {
        if (visible)
        {
            pieces.Add((kind, text));
        }
    }

    /// <summary>The piece's anchor as the current style can express it: bar style has no
    /// center, so center pieces join the top row.</summary>
    private static PieceAnchor AnchorOf(ProgressConfig config, ProgressPiece kind, bool isRing)
    {
        var anchor = kind switch
        {
            ProgressPiece.Elapsed => config.ElapsedTimeAnchor,
            ProgressPiece.Remaining => config.RemainingTimeAnchor,
            ProgressPiece.Total => config.TotalTimeAnchor,
            _ => config.PercentAnchor,
        };
        return !isRing && anchor == PieceAnchor.Center ? PieceAnchor.Top : anchor;
    }

    private static string? Join(List<string> texts)
        => texts.Count > 0 ? string.Join(" / ", texts) : null;
}
