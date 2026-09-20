namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Quick size presets the editor panel offers for the selected element: stretch the
/// element's own size parameters so it spans the canvas along an axis. Horizontal fill
/// also pins the element to the left edge and vertical fill to the top edge (the App
/// layer positions the visual once the sizes are set).
/// </summary>
public enum ElementSizePreset
{
    FillHorizontal,
    FillVertical,
    FillBoth,
}

/// <summary>
/// Pure size presets: maps a preset onto the type-appropriate size fields, clamped to
/// the same ranges the corner-drag policy (<see cref="ElementResizePolicy"/>) enforces,
/// so presets and drags agree on what a valid size is. Types without a matching
/// dimension report no support — the base config and the text-free ratio "none" style
/// have nothing to fill.
/// </summary>
public static class ElementSizePolicy
{
    /// <summary>The presets the element supports, in display order; empty hides the editor row.</summary>
    public static IReadOnlyList<ElementSizePreset> SupportedPresets(ElementConfig config) => config switch
    {
        CoverConfig or SpectrumConfig or VerticalLyricsConfig =>
            [ElementSizePreset.FillHorizontal, ElementSizePreset.FillVertical, ElementSizePreset.FillBoth],
        KaraokeLineConfig or TitleArtistConfig =>
            [ElementSizePreset.FillHorizontal],
        RatioDisplayConfig { Style: RatioDisplayStyle.Bar } or RatioDisplayConfig { Style: RatioDisplayStyle.Wavy } =>
            [ElementSizePreset.FillHorizontal],
        RatioDisplayConfig { Style: RatioDisplayStyle.Ring } =>
            [ElementSizePreset.FillHorizontal, ElementSizePreset.FillVertical, ElementSizePreset.FillBoth],
        _ => [],
    };

    /// <summary>Whether the preset changes anything for this element.</summary>
    public static bool IsSupported(ElementConfig config, ElementSizePreset preset)
        => SupportedPresets(config).Contains(preset);

    /// <summary>Writes the preset's size fields into <paramref name="config"/>; position is the caller's job. Unsupported combinations leave the config untouched.</summary>
    public static void Apply(ElementConfig config, ElementSizePreset preset, double canvasWidth, double canvasHeight)
    {
        if (!IsSupported(config, preset))
        {
            return;
        }

        switch (config)
        {
            case CoverConfig cover:
            {
                // The cover is square: every fill preset stretches the side toward the
                // span it names, staying square.
                var side = preset switch
                {
                    ElementSizePreset.FillHorizontal => canvasWidth,
                    ElementSizePreset.FillVertical => canvasHeight,
                    _ => Math.Min(canvasWidth, canvasHeight),
                };
                side = Math.Clamp(side, ElementResizePolicy.MinCoverSize, ElementResizePolicy.MaxCoverSize);
                cover.Width = side;
                cover.Height = side;
                break;
            }

            case SpectrumConfig spectrum:
            {
                if (preset is ElementSizePreset.FillHorizontal or ElementSizePreset.FillBoth)
                {
                    // Same AutoFill floor as the resize policy: one pixel per bar plus gaps.
                    var barFloor = spectrum.BarCount + Math.Max(0, spectrum.BarCount - 1) * Math.Max(0, spectrum.Gap);
                    var minWidth = Math.Max(ElementResizePolicy.MinSpectrumWidth, barFloor);
                    spectrum.Width = Math.Clamp(canvasWidth, minWidth, ElementResizePolicy.MaxSpectrumWidth);
                }

                if (preset is ElementSizePreset.FillVertical or ElementSizePreset.FillBoth)
                {
                    spectrum.Height = Math.Clamp(
                        canvasHeight, ElementResizePolicy.MinSpectrumHeight, ElementResizePolicy.MaxSpectrumHeight);
                }

                break;
            }

            case VerticalLyricsConfig lyrics:
            {
                if (preset is ElementSizePreset.FillHorizontal or ElementSizePreset.FillBoth)
                {
                    lyrics.MaxWidth = Math.Clamp(canvasWidth, ElementResizePolicy.MinMaxWidth, ElementResizePolicy.MaxMaxWidth);
                }

                if (preset is ElementSizePreset.FillVertical or ElementSizePreset.FillBoth)
                {
                    lyrics.Height = Math.Clamp(
                        canvasHeight, ElementResizePolicy.MinViewportHeight, ElementResizePolicy.MaxViewportHeight);
                }

                break;
            }

            case KaraokeLineConfig karaoke:
                karaoke.MaxWidth = Math.Clamp(canvasWidth, ElementResizePolicy.MinMaxWidth, ElementResizePolicy.MaxMaxWidth);
                break;

            case TitleArtistConfig title:
                title.Width = Math.Clamp(canvasWidth, ElementResizePolicy.MinTitleWidth, ElementResizePolicy.MaxTitleWidth);
                break;

            case RatioDisplayConfig { Style: RatioDisplayStyle.Ring } ring:
            {
                var diameter = preset switch
                {
                    ElementSizePreset.FillHorizontal => canvasWidth,
                    ElementSizePreset.FillVertical => canvasHeight,
                    _ => Math.Min(canvasWidth, canvasHeight),
                };
                ring.RingDiameter = Math.Clamp(diameter, ElementResizePolicy.MinRingDiameter, ElementResizePolicy.MaxRingDiameter);
                break;
            }

            case RatioDisplayConfig { Style: RatioDisplayStyle.Bar or RatioDisplayStyle.Wavy } ratio:
                ratio.BarWidth = Math.Clamp(canvasWidth, ElementResizePolicy.MinBarWidth, ElementResizePolicy.MaxBarWidth);
                break;
        }
    }
}
