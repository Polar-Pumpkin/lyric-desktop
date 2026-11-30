using LyricOverlay.Core.Playback;
using LyricOverlay.Core.YesPlayMusic.Mcp;

namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>
/// Picks a backend at runtime. Legacy YesPlayMusic (0.4.x/1.x) is preferred because it still
/// provides cover art; when it is unreachable the 3.0 MCP server is used instead. Probe results
/// are cached briefly so a stopped player costs one <c>/player</c> attempt per poll rather than
/// two network calls, and the selection latches: once MCP is in use it is kept until three
/// consecutive failures, then the legacy API is tried again (a downgrade or a switch of mode).
/// </summary>
public sealed class AutoPlayerPollSource : IPlayerPollSource
{
    private const long ProbeCacheMs = 10_000;
    private const int McpFailureLimit = 3;

    private readonly IPlayerPollSource _legacy;
    private readonly IPlayerPollSource _mcp;
    private readonly YesPlayMusicMcpClient _diagnostics;
    private readonly Func<YesPlayMusicMode> _mode;
    private readonly IClock _clock;

    private IPlayerPollSource? _selected;
    private YesPlayMusicMode _lastMode = YesPlayMusicMode.Auto;
    private long _probedAtMs = long.MinValue;
    private bool _probeFoundMcp;
    private int _mcpFailures;

    public AutoPlayerPollSource(
        IPlayerPollSource legacy,
        IPlayerPollSource mcp,
        YesPlayMusicMcpClient diagnostics,
        Func<YesPlayMusicMode> mode,
        IClock clock)
    {
        _legacy = legacy;
        _mcp = mcp;
        _diagnostics = diagnostics;
        _mode = mode;
        _clock = clock;
    }

    /// <inheritdoc />
    public PlayerSourceStatus Status => _selected?.Status ?? PlayerSourceStatus.NotRunning;

    /// <inheritdoc />
    public PlayerScales Scales => (_selected ?? _legacy).Scales;

    public async Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken)
    {
        var mode = _mode();
        if (mode != _lastMode)
        {
            // A forced-mode switch must take effect immediately: drop the previous selection
            // and stale probe result instead of waiting for three MCP failures.
            _lastMode = mode;
            _selected = null;
            _mcpFailures = 0;
            _probedAtMs = long.MinValue;
        }

        switch (mode)
        {
            case YesPlayMusicMode.Legacy:
                _selected = _legacy;
                return await _legacy.GetPlayerAsync(cancellationToken);
            case YesPlayMusicMode.Mcp:
                _selected = _mcp;
                return await _mcp.GetPlayerAsync(cancellationToken);
        }

        var legacyTried = false;
        if (_selected == _legacy)
        {
            legacyTried = true;
            var legacyPoll = await _legacy.GetPlayerAsync(cancellationToken);
            if (legacyPoll is not null)
            {
                return legacyPoll;
            }

            _selected = null;
        }
        else if (_selected == _mcp)
        {
            var mcpPoll = await _mcp.GetPlayerAsync(cancellationToken);
            if (mcpPoll is not null)
            {
                _mcpFailures = 0;
                return mcpPoll;
            }

            if (++_mcpFailures < McpFailureLimit)
            {
                return null;
            }

            _mcpFailures = 0;
            _selected = null;
            _probedAtMs = long.MinValue;
        }

        // Reuse the failed legacy attempt from this tick instead of paying a second timeout
        // while the player is closed.
        var legacyAttempt = legacyTried ? null : await _legacy.GetPlayerAsync(cancellationToken);
        if (legacyAttempt is not null)
        {
            _selected = _legacy;
            return legacyAttempt;
        }

        if (!await IsMcpAvailableAsync(cancellationToken))
        {
            return null;
        }

        _selected = _mcp;
        var poll = await _mcp.GetPlayerAsync(cancellationToken);
        if (poll is not null)
        {
            _mcpFailures = 0;
            return poll;
        }

        // The health endpoint answered but the tool call failed; keep MCP selected so the
        // specific status (unauthorized / tool error) reaches the availability message.
        _mcpFailures++;
        return null;
    }

    private async Task<bool> IsMcpAvailableAsync(CancellationToken cancellationToken)
    {
        if (_probedAtMs != long.MinValue && _clock.MonotonicMs - _probedAtMs < ProbeCacheMs)
        {
            return _probeFoundMcp;
        }

        _probedAtMs = _clock.MonotonicMs;
        _probeFoundMcp = await _diagnostics.ProbeHealthAsync(cancellationToken) == McpHealth.Ok;
        return _probeFoundMcp;
    }
}