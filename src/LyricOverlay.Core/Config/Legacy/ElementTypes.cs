namespace LyricOverlay.Core.Config.Legacy;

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

