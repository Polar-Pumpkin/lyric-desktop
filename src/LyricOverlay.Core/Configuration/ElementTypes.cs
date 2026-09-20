namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Overlay element kinds; the same kind may appear multiple times.
/// <see cref="Unknown"/> (the zero value) is the fallback for configs carrying an
/// unrecognized or null type, mirroring the old "no switch case matched" behavior.
/// </summary>
public enum ElementType
{
    Unknown,
    Cover,
    TitleArtist,
    Progress,
    VerticalLyrics,
    KaraokeLine,
    Volume,
    Spectrum,
}

/// <summary>Text alignment for lyrics/title+artist elements.
/// <see cref="Center"/> (the zero value) is the fallback for unrecognized or null values.</summary>
public enum ElementAlignment
{
    Center = 0,
    Left,
    Right,
}

/// <summary>
/// Karaoke sweep (fill) direction, independent of the text alignment.
/// <see cref="FollowAlignment"/> (the zero value) keeps the legacy behavior where the
/// sweep follows the text alignment; it is also the fallback for unrecognized values.
/// </summary>
public enum KaraokeSweepDirection
{
    FollowAlignment = 0,
    LeftToRight,
    RightToLeft,
    CenterOut,
}

/// <summary>Karaoke line-change animation.</summary>
public enum KaraokeTransition
{
    None,
    Fade,
    SlideUp,
    SlideLeft,
}

/// <summary>
/// Shared ratio display render style for the progress and volume elements. <see cref="Bar"/>
/// (the zero value) is the fallback for unrecognized or null style values; <see cref="None"/>
/// hides the bar/ring display (progress = pure text mode, volume = icon+percent only);
/// <see cref="Wavy"/> is a reserved future value that currently renders like <see cref="Bar"/>.
/// </summary>
public enum RatioDisplayStyle
{
    Bar = 0,
    Ring,
    None,
    Wavy,
}

/// <summary>
/// Title+artist line order. <see cref="TitleFirst"/> (the zero value) keeps the legacy
/// title-above-artist layout and is also the fallback for unrecognized or null values.
/// </summary>
public enum TitleArtistLayout
{
    TitleFirst = 0,
    ArtistFirst,
}

/// <summary>
/// Placement of a progress time piece relative to the progress display. <see cref="Top"/>
/// (the zero value) is the fallback for unrecognized or null values. <see cref="Center"/>
/// is only usable by the ring style; the bar style's planner folds center pieces into the
/// top row and the editor does not offer the option.
/// </summary>
public enum PieceAnchor
{
    Top = 0,
    Bottom,
    Left,
    Right,
    Center,
}

/// <summary>
/// Direction spectrum bars grow from the element box: bars anchor at that edge and
/// extend toward the opposite one. <see cref="Up"/> (the zero value) is the default and
/// the fallback for unrecognized or null values; mirroring always unfolds perpendicular
/// to the growth axis.
/// </summary>
public enum SpectrumGrowth
{
    Up = 0,
    Down,
    Left,
    Right,
}

/// <summary>
/// An element's audio-reactive dynamics participation. <see cref="FollowGlobal"/> (the
/// zero value, also the fallback for unrecognized or null values) applies the global
/// <see cref="DynamicsConfig"/>; <see cref="Off"/> keeps the element at its rest pose;
/// <see cref="Custom"/> applies the global shape but scales it by the element's own
/// <see cref="ElementConfig.DynamicsIntensity"/>.
/// </summary>
public enum DynamicsMode
{
    FollowGlobal = 0,
    Off,
    Custom,
}

/// <summary>
/// Single registry for element-type facts: the UI display label and the id slug.
/// Every fact about a type lives here, so adding a type touches this file plus the
/// renderers — not a switch spread across eight files.
/// </summary>
public static class ElementTypeRegistry
{
    /// <summary>All element kinds, in UI display order.</summary>
    public static IReadOnlyList<ElementType> All { get; } = new[]
    {
        ElementType.Cover,
        ElementType.TitleArtist,
        ElementType.Progress,
        ElementType.VerticalLyrics,
        ElementType.KaraokeLine,
        ElementType.Volume,
        ElementType.Spectrum,
    };

    /// <summary>Human-readable label for the edit sidebar.</summary>
    public static string DisplayLabel(this ElementType type) => type switch
    {
        ElementType.Cover => "封面",
        ElementType.TitleArtist => "标题+作者",
        ElementType.Progress => "进度",
        ElementType.VerticalLyrics => "多行歌词",
        ElementType.KaraokeLine => "卡拉 OK",
        ElementType.Volume => "音量",
        ElementType.Spectrum => "频谱",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>Id slug used to build element instance ids.</summary>
    public static string Slug(this ElementType type) => type switch
    {
        ElementType.Cover => "cover",
        ElementType.TitleArtist => "title-artist",
        ElementType.Progress => "progress",
        ElementType.VerticalLyrics => "vertical-lyrics",
        ElementType.KaraokeLine => "karaoke-line",
        ElementType.Volume => "volume",
        ElementType.Spectrum => "spectrum",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };
}
