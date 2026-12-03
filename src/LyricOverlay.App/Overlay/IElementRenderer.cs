using System.Windows;
using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Spectrum;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// Per-frame snapshot shared by every renderer, produced once by <see cref="OverlayClock"/>.
/// In edit mode without a track it carries sample content so every element has something to show.
/// </summary>
public sealed class FrameContext
{
    public double NowSeconds { get; init; }

    public double DeltaSeconds { get; init; }

    public bool Editing { get; init; }

    /// <summary>Player reachable and a track loaded (sample content counts in edit mode).</summary>
    public bool HasTrack { get; init; }

    public string Title { get; init; } = "";

    public string Artists { get; init; } = "";

    public string? CoverUrl { get; init; }

    public double PositionSeconds { get; init; }

    public double DurationSeconds { get; init; }

    public LyricsDocument? Lyrics { get; init; }

    /// <summary>Current line index (−1 before the first line) and its progress 0..1, offset already applied.</summary>
    public int LineIndex { get; init; } = -1;

    public double LineFraction { get; init; }

    /// <summary>Spectrum frame while capture runs; null when idle (renderers use sample bands in edit mode).</summary>
    public SpectrumFrame? Spectrum { get; init; }

    /// <summary>True while the captured audio is above the silence threshold.</summary>
    public bool SpectrumActive { get; init; }

    /// <summary>Endpoint volume; null when no output device.</summary>
    public VolumeState? Volume { get; init; }

    public AudioFeatures Features { get; init; } = AudioFeatures.Idle;

    /// <summary>Shared dynamics envelope (0..1 each); zero when dynamics are off, editing or paused.</summary>
    public float Breath { get; init; }

    public float Pulse { get; init; }

    /// <summary>Local wall-clock time of the frame (clock element).</summary>
    public DateTime LocalTime { get; init; }

    /// <summary>Latest 系统指标 snapshot; null when no 系统状态 element demands sampling.</summary>
    public Core.SystemStatus.SystemMetrics? Metrics { get; init; }

    public LyricLine? Line(int offset = 0)
    {
        var lines = Lyrics?.Lines;
        var index = LineIndex + offset;
        return lines is not null && index >= 0 && index < lines.Count ? lines[index] : null;
    }
}

/// <summary>
/// One element's content. The host (<see cref="ElementHost"/>) owns position, scaling,
/// opacity, shadow and the shared dynamics pop; a renderer only draws its content.
/// </summary>
public interface IElementRenderer
{
    FrameworkElement View { get; }

    /// <summary>Re-applies configuration and theme; called on create and whenever config or theme changes.</summary>
    void Apply(Element element, RenderStyle style);

    /// <summary>Per-frame update; keep it allocation-free when nothing changed.</summary>
    void Tick(FrameContext frame);

    /// <summary>Whether there is anything to show outside edit mode (e.g. lyrics loaded).</summary>
    bool HasContent(FrameContext frame);

    /// <summary>
    /// Dynamics hook beyond the host's scale/glow (karaoke brightening, progress sheen).
    /// <paramref name="intensity"/> is the element's effective intensity, 0 when dynamics are disengaged.
    /// </summary>
    void ApplyDynamics(FrameContext frame, double intensity)
    {
    }
}

/// <summary>Creates a renderer for each element type.</summary>
public sealed class RendererRegistry
{
    private readonly Dictionary<ElementType, Func<IElementRenderer>> _factories = new();

    public RendererRegistry Register(ElementType type, Func<IElementRenderer> factory)
    {
        _factories[type] = factory;
        return this;
    }

    public bool Supports(ElementType type) => _factories.ContainsKey(type);

    public IElementRenderer? Create(ElementType type) => _factories.TryGetValue(type, out var f) ? f() : null;

    /// <summary>The built-in renderers. <paramref name="media"/> drives the 媒体控制元素 (null: buttons stay dimmed).</summary>
    public static RendererRegistry CreateDefault(Core.Playback.CoverImageCache covers, Core.Media.IMediaSession? media = null) => new RendererRegistry()
        .Register(ElementType.Cover, () => new Renderers.CoverRenderer(covers))
        .Register(ElementType.TitleArtist, () => new Renderers.TitleArtistRenderer())
        .Register(ElementType.Progress, () => new Renderers.ProgressRenderer())
        .Register(ElementType.Volume, () => new Renderers.VolumeRenderer())
        .Register(ElementType.Lyrics, () => new Renderers.LyricsRenderer())
        .Register(ElementType.Karaoke, () => new Renderers.KaraokeRenderer())
        .Register(ElementType.Spectrum, () => new Renderers.SpectrumRenderer())
        .Register(ElementType.Clock, () => new Renderers.ClockRenderer())
        .Register(ElementType.MediaControls, () => new Renderers.MediaControlsRenderer(media))
        .Register(ElementType.SystemStatus, () => new Renderers.SystemStatusRenderer());
}
