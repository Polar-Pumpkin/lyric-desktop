namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>Which player backend to use. <see cref="Auto"/> probes the legacy API first, then MCP.</summary>
public enum YesPlayMusicMode
{
    Auto,
    Legacy,
    Mcp,
}

/// <summary>Why the last poll did or did not yield a player snapshot; drives user-facing messages.</summary>
public enum PlayerSourceStatus
{
    /// <summary>A poll succeeded.</summary>
    Connected,

    /// <summary>Neither the legacy API nor an MCP server could be reached.</summary>
    NotRunning,

    /// <summary>The MCP server rejected the request because a Bearer token is required.</summary>
    Unauthorized,

    /// <summary>The MCP server answered but the tool call failed (e.g. no music source loaded).</summary>
    Error,
}

/// <summary>Unit-normalization policy for one player source.</summary>
/// <param name="PositionToSeconds">Multiplier from the source's raw position unit to seconds.</param>
/// <param name="DurationToSeconds">Multiplier from the source's raw duration unit to seconds.</param>
public readonly record struct PlayerScales(double PositionToSeconds, double DurationToSeconds)
{
    /// <summary>Legacy /player API: position seconds, duration milliseconds (curl-measured 2026-08-06).</summary>
    public static PlayerScales LegacyApi { get; } = new(1.0, 0.001);

    /// <summary>3.0 MCP get_now_playing: position and duration are both already seconds.</summary>
    public static PlayerScales Mcp { get; } = new(1.0, 1.0);
}

/// <summary>
/// A source of player snapshots (legacy YesPlayMusic API or 3.0 MCP). Implementations
/// return null when they cannot reach their backend and expose <see cref="Status"/> so the
/// caller can word its availability message; a successful poll with no current track is a
/// non-null <see cref="PlayerPoll"/> with a null <see cref="PlayerPoll.TrackId"/>.
/// </summary>
public interface IPlayerPollSource
{
    Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken);

    /// <summary>Outcome of the most recent <see cref="GetPlayerAsync"/> call.</summary>
    PlayerSourceStatus Status { get; }

    /// <summary>How to normalize the raw position/duration values this source returns.</summary>
    PlayerScales Scales { get; }
}