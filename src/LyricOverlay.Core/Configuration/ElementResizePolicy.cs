namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Which of an element's eight resize grips is being dragged: the four corners plus the
/// midpoint of each edge. Edge grips feed a delta on one axis only (Top/Bottom resize
/// height, Left/Right resize width).
/// </summary>
public enum ResizeHandle
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    Top,
    Bottom,
    Left,
    Right,
}

/// <summary>
/// Pure resize semantics for drag-resizing an element via its selection-box grips (four
/// corners, four edge midpoints): maps a signed size delta to the type-appropriate
/// config fields and clamps them to the same ranges as the edit-panel sliders (the
/// sliders bind to these constants). Text elements scale their font size with the height
/// delta; lyrics/karaoke also widen their region with the width delta. Returns how far
/// the element's top-left must move so left/top grips stay anchored under the pointer.
/// </summary>
public static class ElementResizePolicy
{
    /// <summary>Smallest font size any element can be resized to, in DIPs.</summary>
    public const double MinFontSize = 8;

    /// <summary>Largest font size any element can be resized to, in DIPs.</summary>
    public const double MaxFontSize = 120;

    /// <summary>Narrowest lyrics/karaoke region width, in DIPs.</summary>
    public const double MinMaxWidth = 200;

    /// <summary>Widest lyrics/karaoke region width, in DIPs.</summary>
    public const double MaxMaxWidth = 4000;

    /// <summary>Smallest cover side, in DIPs.</summary>
    public const double MinCoverSize = 40;

    /// <summary>Largest cover side, in DIPs.</summary>
    public const double MaxCoverSize = 800;

    /// <summary>Shortest progress bar, in DIPs.</summary>
    public const double MinBarWidth = 60;

    /// <summary>Longest progress bar, in DIPs.</summary>
    public const double MaxBarWidth = 2000;

    /// <summary>Smallest ring diameter, in DIPs.</summary>
    public const double MinRingDiameter = 40;

    /// <summary>Largest ring diameter, in DIPs.</summary>
    public const double MaxRingDiameter = 800;

    /// <summary>Thinnest ring stroke, in DIPs.</summary>
    public const double MinRingThickness = 2;

    /// <summary>Thickest ring stroke, in DIPs.</summary>
    public const double MaxRingThickness = 40;

    /// <summary>Shortest vertical lyrics viewport height, in DIPs.</summary>
    public const double MinViewportHeight = 100;

    /// <summary>Tallest vertical lyrics viewport height, in DIPs.</summary>
    public const double MaxViewportHeight = 2000;

    /// <summary>Narrowest title+artist text region, in DIPs.</summary>
    public const double MinTitleWidth = 100;

    /// <summary>Widest title+artist text region, in DIPs.</summary>
    public const double MaxTitleWidth = 4000;

    /// <summary>Narrowest spectrum element box, in DIPs (bar width may still clamp it further).</summary>
    public const double MinSpectrumWidth = 60;

    /// <summary>Widest spectrum element box, in DIPs.</summary>
    public const double MaxSpectrumWidth = 4000;

    /// <summary>Shortest spectrum element box, in DIPs.</summary>
    public const double MinSpectrumHeight = 16;

    /// <summary>Tallest spectrum element box, in DIPs.</summary>
    public const double MaxSpectrumHeight = 1000;

    /// <summary>
    /// One-shot resize of a single config: reads the size baselines from
    /// <paramref name="config"/> itself and writes the resized values back into it.
    /// Callers driving a drag gesture must use the two-instance overload instead —
    /// feeding this one the cumulative pointer delta more than once compounds the
    /// resize, because the baseline has already been mutated by the previous call.
    /// </summary>
    public static (double ShiftX, double ShiftY) ApplyResize(
        ElementConfig config,
        ResizeHandle handle,
        double deltaWidth,
        double deltaHeight,
        double referenceHeight,
        double referenceWidth = 0)
        => ApplyResize(config, config, handle, deltaWidth, deltaHeight, referenceHeight, referenceWidth);

    /// <summary>
    /// Applies a grip drag of <paramref name="deltaWidth"/>/<paramref name="deltaHeight"/>
    /// (signed, accumulated from the drag start, grip already applied — edge grips are
    /// single-axis and their passive delta is ignored), reading the size baselines from
    /// the frozen <paramref name="baseline"/> snapshot and writing the resized values
    /// into <paramref name="target"/>. Both must be the same concrete config type;
    /// <paramref name="baseline"/> is left untouched. Because the result is a pure
    /// function of the cumulative delta, repeated calls with the same delta are
    /// idempotent — this is what keeps the dragged grip under the pointer across the
    /// many mouse-move events of one drag. <paramref name="referenceHeight"/> is the
    /// element's rendered height when the drag started, used to scale font sizes
    /// proportionally; <paramref name="referenceWidth"/> is the rendered width at drag
    /// start, used as the baseline when a width-resizable type has no explicit width
    /// yet. Returns how far the element's top-left must move from its drag-start
    /// position; zero means that axis stays anchored.
    /// </summary>
    public static (double ShiftX, double ShiftY) ApplyResize(
        ElementConfig baseline,
        ElementConfig target,
        ResizeHandle handle,
        double deltaWidth,
        double deltaHeight,
        double referenceHeight,
        double referenceWidth = 0)
    {
        var isLeft = handle is ResizeHandle.TopLeft or ResizeHandle.BottomLeft or ResizeHandle.Left;
        var isTop = handle is ResizeHandle.TopLeft or ResizeHandle.TopRight or ResizeHandle.Top;
        // Edge grips are strictly single-axis: zero the passive delta here so the
        // policy — not each caller — owns that contract.
        switch (handle)
        {
            case ResizeHandle.Left or ResizeHandle.Right:
                deltaHeight = 0;
                break;
            case ResizeHandle.Top or ResizeHandle.Bottom:
                deltaWidth = 0;
                break;
        }

        // Vertical grips resize the ring's diameter through the height axis.
        var diameterDelta = handle is ResizeHandle.Top or ResizeHandle.Bottom ? deltaHeight : deltaWidth;

        switch (target)
        {
            case CoverConfig cover:
            {
                var from = (CoverConfig)baseline;
                var baselineWidth = from.Width > 0 ? from.Width : CoverConfig.DefaultCoverSize;
                var baselineHeight = from.Height > 0 ? from.Height : CoverConfig.DefaultCoverSize;
                var width = MathUtils.Clamp(baselineWidth + deltaWidth, MinCoverSize, MaxCoverSize);
                var height = MathUtils.Clamp(baselineHeight + deltaHeight, MinCoverSize, MaxCoverSize);
                cover.Width = width;
                cover.Height = height;
                return (isLeft ? baselineWidth - width : 0, isTop ? baselineHeight - height : 0);
            }

            case SpectrumConfig spectrum:
            {
                // AutoFill sizing: width and height are free, but the width may never
                // shrink below one pixel per bar (plus gaps) so every band stays visible.
                var from = (SpectrumConfig)baseline;
                var minWidth = from.BarCount + Math.Max(0, from.BarCount - 1) * from.Gap;
                var floor = Math.Max(MinSpectrumWidth, minWidth);
                var baselineWidth = from.Width;
                var baselineHeight = from.Height;
                var width = MathUtils.Clamp(baselineWidth + deltaWidth, floor, MaxSpectrumWidth);
                var height = MathUtils.Clamp(baselineHeight + deltaHeight, MinSpectrumHeight, MaxSpectrumHeight);
                spectrum.Width = width;
                spectrum.Height = height;
                return (isLeft ? baselineWidth - width : 0, isTop ? baselineHeight - height : 0);
            }

            case RatioDisplayConfig ratio when ratio.Style == RatioDisplayStyle.None:
                return (0, 0);

            case RatioDisplayConfig ratio when ratio.Style == RatioDisplayStyle.Ring:
            {
                var baselineDiameter = ((RatioDisplayConfig)baseline).RingDiameter;
                var diameter = MathUtils.Clamp(baselineDiameter + diameterDelta, MinRingDiameter, MaxRingDiameter);
                ratio.RingDiameter = diameter;
                return (isLeft ? baselineDiameter - diameter : 0, isTop ? baselineDiameter - diameter : 0);
            }

            case RatioDisplayConfig ratio:
            {
                var baselineBar = ((RatioDisplayConfig)baseline).BarWidth;
                var width = MathUtils.Clamp(baselineBar + deltaWidth, MinBarWidth, MaxBarWidth);
                ratio.BarWidth = width;
                return (isLeft ? baselineBar - width : 0, 0);
            }

            case VerticalLyricsConfig lyrics:
            {
                var from = (VerticalLyricsConfig)baseline;
                var baselineWidth = from.MaxWidth;
                var width = MathUtils.Clamp(baselineWidth + deltaWidth, MinMaxWidth, MaxMaxWidth);
                lyrics.MaxWidth = width;

                var baselineHeight = from.Height > 0 ? from.Height : VerticalLyricsConfig.DefaultViewportHeight;
                var height = MathUtils.Clamp(baselineHeight + deltaHeight, MinViewportHeight, MaxViewportHeight);
                lyrics.Height = height;
                return (isLeft ? baselineWidth - width : 0, isTop ? baselineHeight - height : 0);
            }

            case KaraokeLineConfig karaoke:
            {
                var from = (KaraokeLineConfig)baseline;
                var baselineWidth = from.MaxWidth;
                var width = MathUtils.Clamp(baselineWidth + deltaWidth, MinMaxWidth, MaxMaxWidth);
                karaoke.MaxWidth = width;
                return (isLeft ? baselineWidth - width : 0, ScaleFontTopShift(from, karaoke, deltaHeight, referenceHeight, isTop));
            }

            case TitleArtistConfig title:
            {
                var from = (TitleArtistConfig)baseline;
                var baselineWidth = from.Width > 0 ? from.Width : referenceWidth;
                var width = MathUtils.Clamp(baselineWidth + deltaWidth, MinTitleWidth, MaxTitleWidth);
                title.Width = width;
                return (isLeft ? baselineWidth - width : 0, ScaleFontTopShift(from, title, deltaHeight, referenceHeight, isTop));
            }

            default:
                return (0, 0);
        }
    }

    /// <summary>
    /// Scales the target's font size from the baseline font by the height delta and
    /// returns how far the top edge must move from its drag-start position so top
    /// corners keep the pointer on the region corner: the font delta in DIPs, so the
    /// region grows/falls with the text rather than staying put.
    /// </summary>
    private static double ScaleFontTopShift(TextElementConfig baseline, TextElementConfig target, double deltaHeight, double referenceHeight, bool isTop)
    {
        var startFont = baseline.FontSize;
        target.FontSize = ScaleFont(startFont, deltaHeight, referenceHeight);
        return isTop ? startFont - target.FontSize : 0;
    }

    private static double ScaleFont(double fontSize, double deltaHeight, double referenceHeight)
    {
        if (referenceHeight <= 0)
        {
            return fontSize;
        }

        var factor = Math.Max(0, (referenceHeight + deltaHeight) / referenceHeight);
        return MathUtils.Clamp(fontSize * factor, MinFontSize, MaxFontSize);
    }
}
