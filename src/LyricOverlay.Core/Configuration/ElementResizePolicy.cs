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

        switch (config)
        {
            case CoverConfig cover:
            {
                var baselineWidth = cover.Width > 0 ? cover.Width : CoverConfig.DefaultCoverSize;
                var baselineHeight = cover.Height > 0 ? cover.Height : CoverConfig.DefaultCoverSize;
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
                var minWidth = spectrum.BarCount + Math.Max(0, spectrum.BarCount - 1) * spectrum.Gap;
                var floor = Math.Max(MinSpectrumWidth, minWidth);
                var baselineWidth = spectrum.Width;
                var baselineHeight = spectrum.Height;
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
                var baseline = ratio.RingDiameter;
                var diameter = MathUtils.Clamp(baseline + deltaWidth, MinRingDiameter, MaxRingDiameter);
                ratio.RingDiameter = diameter;
                return (isLeft ? baseline - diameter : 0, isTop ? baseline - diameter : 0);
            }

            case RatioDisplayConfig ratio:
            {
                var baseline = ratio.BarWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinBarWidth, MaxBarWidth);
                ratio.BarWidth = width;
                return (isLeft ? baseline - width : 0, 0);
            }

            case VerticalLyricsConfig lyrics:
            {
                var baseline = lyrics.MaxWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinMaxWidth, MaxMaxWidth);
                lyrics.MaxWidth = width;

                var baselineHeight = lyrics.Height > 0 ? lyrics.Height : VerticalLyricsConfig.DefaultViewportHeight;
                var height = MathUtils.Clamp(baselineHeight + deltaHeight, MinViewportHeight, MaxViewportHeight);
                lyrics.Height = height;
                return (isLeft ? baseline - width : 0, isTop ? baselineHeight - height : 0);
            }

            case KaraokeLineConfig karaoke:
            {
                var baseline = karaoke.MaxWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinMaxWidth, MaxMaxWidth);
                karaoke.MaxWidth = width;
                return (isLeft ? baseline - width : 0, ScaleFontTopShift(karaoke, deltaHeight, referenceHeight, isTop));
            }

            case TitleArtistConfig title:
            {
                var baseline = title.Width > 0 ? title.Width : referenceWidth;
                var width = MathUtils.Clamp(baseline + deltaWidth, MinTitleWidth, MaxTitleWidth);
                title.Width = width;
                return (isLeft ? baseline - width : 0, ScaleFontTopShift(title, deltaHeight, referenceHeight, isTop));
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
    private static double ScaleFontTopShift(TextElementConfig config, double deltaHeight, double referenceHeight, bool isTop)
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
