namespace LyricOverlay.Core.Configuration;

/// <summary>
/// One frame of a ratio display element's text layout: the merged row per anchor (null when
/// nothing sits there), or a single plain row when the bar/ring is hidden in none style.
/// Progress and volume elements both plan into this shape; the WPF renderer only consumes it.
/// </summary>
public sealed class RatioLayoutPlan
{
    public RatioLayoutPlan(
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

    /// <summary>Whether the bar/ring is hidden in none style, so all pieces merge into one centered row.</summary>
    public bool IsPlainText { get; }

    /// <summary>Merged single row when the bar/ring is hidden; every anchor is ignored.</summary>
    public string? PlainTextRow { get; }

    public string? TopRow { get; }

    public string? BottomRow { get; }

    public string? LeftRow { get; }

    public string? RightRow { get; }

    public string? CenterRow { get; }
}

/// <summary>
/// Shared pure layout planning for ratio display elements: groups the visible pieces by their
/// anchor, merges same-anchor pieces into one row joined with the element-specific separator
/// (time pieces use " / ", volume pieces sit side by side with no separator), applies the
/// plain-text degradation (none style) and folds anchors the current style cannot express
/// (center in bar style joins the top row). Progress and volume planners both delegate here.
/// </summary>
public static class RatioDisplayLayout
{
    public static RatioLayoutPlan Plan(
        bool isPlainText,
        bool isRing,
        IReadOnlyList<(PieceAnchor Anchor, string Text)> pieces,
        string separator)
    {
        if (isPlainText)
        {
            return new RatioLayoutPlan(
                isPlainText: true,
                plainTextRow: pieces.Count > 0 ? string.Join(separator, pieces.Select(piece => piece.Text)) : null,
                topRow: null, bottomRow: null, leftRow: null, rightRow: null, centerRow: null);
        }

        var top = new List<string>();
        var bottom = new List<string>();
        var left = new List<string>();
        var right = new List<string>();
        var center = new List<string>();
        foreach (var (anchor, text) in pieces)
        {
            switch (EffectiveAnchor(anchor, isRing))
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

        return new RatioLayoutPlan(
            isPlainText: false,
            plainTextRow: null,
            topRow: Join(top, separator),
            bottomRow: Join(bottom, separator),
            leftRow: Join(left, separator),
            rightRow: Join(right, separator),
            centerRow: Join(center, separator));
    }

    /// <summary>The piece's anchor as the current style can express it: bar style has no
    /// center, so center pieces join the top row.</summary>
    private static PieceAnchor EffectiveAnchor(PieceAnchor anchor, bool isRing)
        => !isRing && anchor == PieceAnchor.Center ? PieceAnchor.Top : anchor;

    private static string? Join(List<string> texts, string separator)
        => texts.Count > 0 ? string.Join(separator, texts) : null;
}
