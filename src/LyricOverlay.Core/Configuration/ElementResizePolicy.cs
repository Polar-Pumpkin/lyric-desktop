namespace LyricOverlay.Core.Configuration;

/// <summary>Which corner of an element's selection box is being dragged.</summary>
public enum ResizeCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>
/// Pure resize semantics for drag-resizing an element via its corner handles: maps a
/// signed size delta to the type-appropriate config fields and clamps them to the same
/// ranges as the edit-panel sliders (the sliders bind to these constants). Text elements
/// scale their font size with the height delta; lyrics/karaoke also widen their region
/// with the width delta. Returns how far the element's top-left must move so left/top
/// corners stay anchored under the pointer.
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

    /// <summary>Shortest vertical lyrics viewport height, in DIPs.</summary>
    public const double MinViewportHeight = 100;

    /// <summary>Tallest vertical lyrics viewport height, in DIPs.</summary>
    public const double MaxViewportHeight = 2000;

    /// <summary>Narrowest title+artist text region, in DIPs.</summary>
    public const double MinTitleWidth = 100;

    /// <summary>Widest title+artist text region, in DIPs.</summary>
    public const double MaxTitleWidth = 4000;

    /// <summary>
    /// Applies a corner drag of <paramref name="deltaWidth"/>/<paramref name="deltaHeight"/>
    /// (signed, corner already applied) to <paramref name="config"/>, mutating the size
    /// fields per type. <paramref name="referenceHeight"/> is the element's rendered height
    /// when the drag started, used to scale font sizes proportionally;
    /// <paramref name="referenceWidth"/> is the rendered width at drag start, used as the
    /// baseline when a width-resizable type has no explicit width yet. Returns the amount
    /// the element's top-left must move; zero means that axis stays anchored.
    /// </summary>
    public static (double ShiftX, double ShiftY) ApplyResize(
        ElementConfig config,
        ResizeCorner corner,
        double deltaWidth,
        double deltaHeight,
        double referenceHeight,
        double referenceWidth = 0)
    {
        var isLeft = corner is ResizeCorner.TopLeft or ResizeCorner.BottomLeft;
        var isTop = corner is ResizeCorner.TopLeft or ResizeCorner.TopRight;

        switch (config.Type)
        {
            case ElementTypes.Cover:
            {
                var baselineWidth = config.Width > 0 ? config.Width : ElementConfig.DefaultCoverSize;
                var baselineHeight = config.Height > 0 ? config.Height : ElementConfig.DefaultCoverSize;
                var width = MathUtils.Clamp(baselineWidth + deltaWidth, MinCoverSize, MaxCoverSize);
                var height = MathUtils.Clamp(baselineHeight + deltaHeight, MinCoverSize, MaxCoverSize);
                config.Width = width;
                config.Height = height;
                return (isLeft ? baselineWidth - width : 0, isTop ? baselineHeight - height : 0);
            }

            case ElementTypes.Progress:
            {
                var baseline = config.BarWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinBarWidth, MaxBarWidth);
                config.BarWidth = width;
                return (isLeft ? baseline - width : 0, 0);
            }

            case ElementTypes.VerticalLyrics:
            {
                var baseline = config.MaxWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinMaxWidth, MaxMaxWidth);
                config.MaxWidth = width;

                var baselineHeight = config.Height > 0 ? config.Height : ElementConfig.DefaultViewportHeight;
                var height = MathUtils.Clamp(baselineHeight + deltaHeight, MinViewportHeight, MaxViewportHeight);
                config.Height = height;
                return (isLeft ? baseline - width : 0, isTop ? baselineHeight - height : 0);
            }

            case ElementTypes.KaraokeLine:
            {
                var baseline = config.MaxWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinMaxWidth, MaxMaxWidth);
                config.MaxWidth = width;
                return (isLeft ? baseline - width : 0, ScaleFontTopShift(config, deltaHeight, referenceHeight, isTop));
            }

            case ElementTypes.TitleArtist:
            {
                var baseline = config.Width > 0 ? config.Width : referenceWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinTitleWidth, MaxTitleWidth);
                config.Width = width;
                return (isLeft ? baseline - width : 0, ScaleFontTopShift(config, deltaHeight, referenceHeight, isTop));
            }

            default:
                return (0, 0);
        }
    }

    /// <summary>
    /// Scales the config's font size by the height delta and returns how far the top edge
    /// must move so top corners keep the pointer on the region corner: the font delta in
    /// DIPs, so the region grows/falls with the text rather than staying put.
    /// </summary>
    private static double ScaleFontTopShift(ElementConfig config, double deltaHeight, double referenceHeight, bool isTop)
    {
        var oldFont = config.FontSize;
        config.FontSize = ScaleFont(oldFont, deltaHeight, referenceHeight);
        return isTop ? oldFont - config.FontSize : 0;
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
