using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Media;

/// <summary>Snapshot of the 系统媒体会话 (SMTC current session); <see cref="None"/> when no player exposes one.</summary>
public sealed record MediaSessionState(bool HasSession, bool IsPlaying, bool CanPlayPause, bool CanPrevious, bool CanNext)
{
    public static readonly MediaSessionState None = new(false, false, false, false, false);
}

/// <summary>
/// System media session control (ADR 0005). Core only defines the contract so tests can use a fake;
/// the App implementation raises <see cref="StateChanged"/> on the UI thread.
/// </summary>
public interface IMediaSession
{
    MediaSessionState State { get; }

    event EventHandler? StateChanged;

    Task PreviousAsync();

    Task PlayPauseAsync();

    Task NextAsync();
}

public static class MediaButtons
{
    /// <summary>
    /// Whether a 媒体按钮 can act right now. <paramref name="muted"/> is the endpoint mute state,
    /// null when there is no output device. Unavailable buttons are drawn dimmed and are not clickable.
    /// </summary>
    public static bool IsAvailable(MediaButtonKind kind, MediaSessionState state, bool? muted) => kind switch
    {
        MediaButtonKind.Previous => state.HasSession && state.CanPrevious,
        MediaButtonKind.PlayPause => state.HasSession && state.CanPlayPause,
        MediaButtonKind.Next => state.HasSession && state.CanNext,
        MediaButtonKind.Mute => muted is not null,
        _ => false,
    };

    /// <summary>Segoe MDL2 / Fluent glyph: play/pause follows the session, mute follows the endpoint.</summary>
    public static string Glyph(MediaButtonKind kind, bool playing, bool muted) => kind switch
    {
        MediaButtonKind.Previous => "",
        MediaButtonKind.PlayPause => playing ? "" : "",
        MediaButtonKind.Next => "",
        MediaButtonKind.Mute => muted ? "" : "",
        _ => "",
    };
}

/// <summary>Square button cell in element-local coordinates.</summary>
public readonly record struct MediaButtonRect(double Left, double Top, double Size)
{
    public bool Contains(double x, double y)
        => Size > 0 && x >= Left && x < Left + Size && y >= Top && y < Top + Size;
}

/// <summary>Pure layout of the button row/column, shared by the renderer and per-button hit-testing.</summary>
public static class MediaButtonLayout
{
    public static IReadOnlyList<MediaButtonRect> Arrange(int count, MediaOrientation orientation, double size, double spacing)
    {
        size = Math.Max(0, size);
        spacing = Math.Max(0, spacing);
        var rects = new MediaButtonRect[Math.Max(0, count)];
        for (var i = 0; i < rects.Length; i++)
        {
            var offset = i * (size + spacing);
            rects[i] = orientation == MediaOrientation.Vertical
                ? new MediaButtonRect(0, offset, size)
                : new MediaButtonRect(offset, 0, size);
        }

        return rects;
    }

    public static (double Width, double Height) Extent(int count, MediaOrientation orientation, double size, double spacing)
    {
        if (count <= 0)
        {
            return (0, 0);
        }

        size = Math.Max(0, size);
        var length = count * size + (count - 1) * Math.Max(0, spacing);
        return orientation == MediaOrientation.Vertical ? (size, length) : (length, size);
    }

    /// <summary>Index of the button containing the point, or -1 (gaps between buttons hit nothing).</summary>
    public static int Hit(IReadOnlyList<MediaButtonRect> rects, double x, double y)
    {
        for (var i = 0; i < rects.Count; i++)
        {
            if (rects[i].Contains(x, y))
            {
                return i;
            }
        }

        return -1;
    }
}
