namespace LyricOverlay.Core.Volume;

/// <summary>
/// The volume icon's five states. <see cref="Muted"/> replaces the level-based state when the
/// endpoint is muted; the percent text and bar/ring ratio keep using the pre-mute level.
/// </summary>
public enum VolumeIconState
{
    Muted,
    Zero,
    Low,
    Mid,
    High,
}

/// <summary>
/// Everything the volume element renders from one <see cref="VolumeState"/>: the icon glyph,
/// the percent text and the fill ratio. Computed once per frame by <see cref="VolumeStatus.Calculate"/>
/// and consumed by both the layout planner and the renderer, so the three views can never
/// disagree about which state produced them.
/// </summary>
/// <param name="IconGlyph">Segoe MDL2 Assets codepoint for the current five-state icon.</param>
/// <param name="PercentText">Rounded whole percent, e.g. "87%".</param>
/// <param name="Ratio">Bar/ring fill ratio in [0, 1].</param>
public readonly record struct VolumeDisplayState(string IconGlyph, string PercentText, double Ratio);

/// <summary>
/// Pure calculation from a <see cref="VolumeState"/> to everything the volume element renders:
/// the five-state icon glyph (Segoe MDL2 Assets codepoints), the rounded percent text and the
/// bar/ring ratio. Thresholds are fixed at 33% and 67%; the level is clamped to [0, 1] so
/// providers reporting out-of-range scalars degrade gracefully.
/// </summary>
public static class VolumeStatus
{
    /// <summary>Icon state threshold: levels in (0, 0.33] render the low-wave glyph.</summary>
    public const double LowThreshold = 0.33;

    /// <summary>Icon state threshold: levels in (0.33, 0.67] render the mid-wave glyph.</summary>
    public const double MidThreshold = 0.67;

    /// <summary>Segoe MDL2 Assets glyphs (Mute, Volume0..Volume3); the icon font is a rendering concern of the app layer.</summary>
    public const string MutedGlyph = "\uE74F";
    public const string ZeroGlyph = "\uE992";
    public const string LowGlyph = "\uE993";
    public const string MidGlyph = "\uE994";
    public const string HighGlyph = "\uE995";

    /// <summary>The clamped level in [0, 1], the single source for text and ratio.</summary>
    public static double ClampedLevel(VolumeState state) => Math.Clamp(state.Level, 0, 1);

    /// <summary>The icon state: muted wins, otherwise the four level bands at the 33/67
    /// thresholds — (0, 0.33] low, (0.33, 0.67) mid, [0.67, 1] high.</summary>
    public static VolumeIconState IconState(VolumeState state)
    {
        if (state.IsMuted)
        {
            return VolumeIconState.Muted;
        }

        var level = ClampedLevel(state);
        if (level <= 0)
        {
            return VolumeIconState.Zero;
        }

        if (level <= LowThreshold)
        {
            return VolumeIconState.Low;
        }

        return level < MidThreshold ? VolumeIconState.Mid : VolumeIconState.High;
    }

    /// <summary>The Segoe MDL2 Assets glyph for the given icon state.</summary>
    public static string IconGlyph(VolumeIconState state) => state switch
    {
        VolumeIconState.Muted => MutedGlyph,
        VolumeIconState.Zero => ZeroGlyph,
        VolumeIconState.Low => LowGlyph,
        VolumeIconState.Mid => MidGlyph,
        _ => HighGlyph,
    };

    /// <summary>The rounded whole percent text (e.g. "87%"); the level clamps to [0, 1] first.</summary>
    public static string PercentText(VolumeState state)
        => $"{Math.Round(ClampedLevel(state) * 100)}%";

    /// <summary>The bar/ring fill ratio in [0, 1]; the level clamps to [0, 1] first.</summary>
    public static double Ratio(VolumeState state) => ClampedLevel(state);

    /// <summary>Computes the icon glyph, percent text and ratio for one volume state — the
    /// single call the frame hook makes; the planner and renderer both consume the result.</summary>
    public static VolumeDisplayState Calculate(VolumeState state)
        => new(IconGlyph(IconState(state)), PercentText(state), Ratio(state));
}
