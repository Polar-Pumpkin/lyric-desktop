namespace LyricOverlay.Core.Config;

/// <summary>Overlay element types. <see cref="Unknown"/> preserves elements of unrecognized type.</summary>
public enum ElementType
{
    Unknown,
    Cover,
    TitleArtist,
    Progress,
    Lyrics,
    Karaoke,
    Volume,
    Spectrum,

    // Appended only: values are serialized by name, but keep declaration order stable.
    Clock,
    MediaControls,
    SystemStatus,
}

/// <summary>媒体按钮: one button of the 媒体控制元素. Appended only.</summary>
public enum MediaButtonKind
{
    Previous = 0,
    PlayPause,
    Next,
    Mute,
}

/// <summary>How the media buttons are laid out.</summary>
public enum MediaOrientation
{
    Horizontal = 0,
    Vertical,
}

/// <summary>Horizontal placement of content inside the element frame.</summary>
public enum HorizontalAlign
{
    Center = 0,
    Left,
    Right,
}

/// <summary>Vertical placement of content inside the element frame.</summary>
public enum VerticalAlign
{
    Center = 0,
    Top,
    Bottom,
}

/// <summary>Nine-grid anchor: which point of the work area (and of the element) the offset is measured from.</summary>
public enum Anchor
{
    Center = 0,
    TopLeft,
    Top,
    TopRight,
    Left,
    Right,
    BottomLeft,
    Bottom,
    BottomRight,
}

public enum TextAlign
{
    Center = 0,
    Left,
    Right,
}

public enum TextWeight
{
    Normal = 0,
    Light,
    SemiBold,
    Bold,
}

/// <summary>Karaoke fill direction. <see cref="Auto"/> always sweeps left to right (reading direction).</summary>
public enum SweepDirection
{
    Auto = 0,
    LeftToRight,
    RightToLeft,
    CenterOut,
}

public enum LineTransition
{
    Fade = 0,
    None,
    SlideUp,
    SlideLeft,
}

public enum SecondaryLineMode
{
    None = 0,
    Translation,
    Romanization,
    TranslationAndRomanization,
}

public enum RatioStyle
{
    Bar = 0,
    Ring,
    None,
}

public enum TitleOrder
{
    TitleFirst = 0,
    ArtistFirst,
}

public enum SpectrumGrowth
{
    Up = 0,
    Down,
    Left,
    Right,
}

public enum DynamicsMode
{
    FollowGlobal = 0,
    Off,
    Custom,
}

/// <summary>An information piece placed around a ratio display (progress / volume).</summary>
public enum PartKind
{
    Elapsed = 0,
    Remaining,
    Total,
    Percent,
    VolumeIcon,
    VolumePercent,
}

/// <summary>Where a part sits relative to the bar or ring.</summary>
public enum PartPlacement
{
    Top = 0,
    Bottom,
    Left,
    Right,
    Center,
}

public enum ConnectionMode
{
    Auto = 0,
    LegacyApi,
    Mcp,
}

public enum DisplayMode
{
    Primary = 0,
    ByDeviceName,
    FollowCursorAtStart,
}

public enum FullscreenAction
{
    None = 0,
    Hide,
    SwitchLayout,
}

public enum ProcessAction
{
    Hide = 0,
    Dim,
    SwitchLayout,
}
