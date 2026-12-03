using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Presentation;

/// <summary>
/// Text rows around a ratio display (progress / volume). Each row is the parts placed there,
/// joined in their configured order; null when nothing sits there. With <see cref="RatioStyle.None"/>
/// every part merges into <see cref="Top"/> and the bar/ring is hidden.
/// </summary>
public sealed record RatioRows(string? Top, string? Bottom, string? Left, string? Right, string? Center, bool IsPlainText)
{
    public static readonly RatioRows Empty = new(null, null, null, null, null, false);

    /// <summary>
    /// Plans the rows for <paramref name="props"/>. <paramref name="text"/> supplies each part's
    /// current text; parts it returns null or empty for are skipped. Bar style has no center,
    /// so center parts join the top row.
    /// </summary>
    public static RatioRows Plan(RatioProps props, Func<PartKind, string?> text, string separator)
    {
        var plain = props.Style == RatioStyle.None;
        var ring = props.Style == RatioStyle.Ring;
        var rows = new List<string>?[5];
        foreach (var part in props.Parts)
        {
            var value = text(part.Kind);
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var placement = plain || (!ring && part.Placement == PartPlacement.Center) ? PartPlacement.Top : part.Placement;
            (rows[(int)placement] ??= new()).Add(value);
        }

        string? Row(PartPlacement p) => rows[(int)p] is { } list ? string.Join(separator, list) : null;
        return new RatioRows(Row(PartPlacement.Top), Row(PartPlacement.Bottom), Row(PartPlacement.Left), Row(PartPlacement.Right), Row(PartPlacement.Center), plain);
    }

    /// <summary>
    /// <paramref name="text"/> with every ASCII digit replaced by '0', so a layout sample sized from it
    /// fits any value of the same shape (e.g. "4:05" -&gt; "0:00") even in fonts without tabular digits.
    /// </summary>
    public static string? DigitTemplate(string? text)
        => text is null ? null : new string(text.Select(c => c is >= '0' and <= '9' ? '0' : c).ToArray());

    /// <summary>Separator between parts sharing a row: time parts read "1:02 / 3:45", volume parts sit side by side.</summary>
    public static string SeparatorFor(ElementType type) => type == ElementType.Progress ? " / " : " ";
}
