namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>Snapshot of the YesPlayMusic player state as served by the local API.</summary>
/// <param name="TrackId">Track id as string, or null when nothing is playing.</param>
/// <param name="Title">Track title.</param>
/// <param name="Artists">Artist names, in display order.</param>
/// <param name="AlbumName">Album name, or null when unknown.</param>
/// <param name="PicUrl">Album cover URL, or null when unknown.</param>
/// <param name="PositionRaw">Playback position in the player's raw unit (seconds assumed by default).</param>
/// <param name="DurationRaw">Track duration in the player's raw unit (0 when unknown).</param>
public sealed record PlayerPoll(
    string? TrackId,
    string Title,
    IReadOnlyList<string> Artists,
    string? AlbumName,
    string? PicUrl,
    double PositionRaw,
    double DurationRaw = 0);
