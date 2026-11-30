namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>Snapshot of the YesPlayMusic player state from either player source.</summary>
/// <param name="TrackId">Track id as string, or null when nothing is playing.</param>
/// <param name="Title">Track title.</param>
/// <param name="Artists">Artist names, in display order.</param>
/// <param name="PicUrl">Album cover URL, or null when unknown (the 3.0 MCP source cannot supply one yet).</param>
/// <param name="PositionRaw">Playback position in the source's raw unit; see <see cref="PlayerScales"/>.</param>
/// <param name="DurationRaw">Track duration in the source's raw unit (0 when unknown).</param>
/// <param name="IsPlaying">Explicit play/pause state when the source reports it (3.0 MCP), otherwise null.</param>
/// <param name="Source">Music source id reported by 3.0 (e.g. "netease", "local"), otherwise null.</param>
public sealed record PlayerPoll(
    string? TrackId,
    string Title,
    IReadOnlyList<string> Artists,
    string? PicUrl,
    double PositionRaw,
    double DurationRaw = 0,
    bool? IsPlaying = null,
    string? Source = null)
{
    /// <summary>
    /// Identity used for track-change detection, lyric caching and manual-lyric matching.
    /// 3.0 track ids are only unique within a music source, so the source id is prefixed;
    /// the legacy API has a single id space and keeps the bare id (cache files stay valid).
    /// </summary>
    public string? TrackKey => TrackId is null ? null : Source is null ? TrackId : $"{Source}:{TrackId}";
}
