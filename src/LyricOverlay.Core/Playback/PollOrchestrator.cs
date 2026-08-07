using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Playback;

/// <summary>
/// Owns the poll-driven playback state machine: YesPlayMusic availability transitions,
/// track-change detection, the lyrics resolution lifecycle with its race guards, and
/// manual-lyrics overrides. The UI layer drives it with polls (or lets it poll itself)
/// and reacts to its events; it holds no UI types. In-flight lyrics resolution is
/// guarded so a stale result can never overwrite a newer track's lyrics.
/// </summary>
public sealed class PollOrchestrator
{
    private readonly PlayerApiClient _client;
    private readonly ProgressTracker _tracker;
    private readonly LyricsResolver _lyricsResolver;
    private readonly IClock _clock;
    private readonly double _durationToSecondsScale;

    private CancellationTokenSource? _cts;
    private bool _initialPolled;
    private bool _ypmAvailable;
    private PlayerPoll? _lastPoll;
    private string? _lyricsTrackId;
    private bool _manualApplied;

    /// <summary>User-facing notifications (YPM unavailable, lyrics missing, ...).</summary>
    public event EventHandler<string>? BalloonRequested;

    /// <summary>Raised when YesPlayMusic availability changes; false = hide everything.</summary>
    public event EventHandler<bool>? AvailabilityChanged;

    /// <summary>Raised when a poll is applied to the current track (including no-track polls).</summary>
    public event EventHandler<PlayerPoll?>? TrackApplied;

    /// <summary>Raised when lyrics for the current track have been resolved.</summary>
    public event EventHandler<LyricsDocument>? LyricsApplied;

    public bool IsAvailable => _ypmAvailable;

    public PlayerPoll? CurrentPoll => _lastPoll;

    public bool HasTrack => _lastPoll?.TrackId is not null;

    public CancellationToken PollingToken => _cts?.Token ?? CancellationToken.None;

    public PollOrchestrator(
        PlayerApiClient client,
        ProgressTracker tracker,
        LyricsResolver lyricsResolver,
        IClock clock,
        double durationToSecondsScale)
    {
        _client = client;
        _tracker = tracker;
        _lyricsResolver = lyricsResolver;
        _clock = clock;
        _durationToSecondsScale = durationToSecondsScale;
    }

    public void StartPolling() => _cts = new CancellationTokenSource();

    public void StopPolling()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    /// <summary>Polls the player once and feeds the result into the state machine.
    /// Lyrics resolution, when started, runs without blocking the poll cadence.</summary>
    public async Task PollLoopTickAsync(CancellationToken ct)
    {
        var poll = await _client.GetPlayerAsync(ct);
        _ = HandlePollAsync(poll);
    }

    /// <summary>
    /// Feeds one poll result into the state machine. Returns the in-flight lyrics
    /// resolution task when a track was applied (never faults; stale results are
    /// discarded by the race guards), otherwise a completed task.
    /// </summary>
    public Task HandlePollAsync(PlayerPoll? poll)
    {
        if (poll is null)
        {
            if (!_ypmAvailable && _initialPolled)
            {
                return Task.CompletedTask;
            }

            _initialPolled = true;
            _ypmAvailable = false;
            _lastPoll = null;
            AvailabilityChanged?.Invoke(this, false);
            BalloonRequested?.Invoke(this, "YesPlayMusic 未运行，歌词元素已隐藏");
            return Task.CompletedTask;
        }

        var recovered = !_ypmAvailable;
        if (recovered)
        {
            _ypmAvailable = true;
            AvailabilityChanged?.Invoke(this, true);
            BalloonRequested?.Invoke(this, "YesPlayMusic 已连接");
        }

        var snapshot = new PlaybackSnapshot(poll.TrackId, poll.PositionRaw, _clock.MonotonicMs);
        var update = _tracker.Update(snapshot);
        if (update.TrackChanged || recovered)
        {
            return ApplyTrackAsync(poll);
        }

        if (poll.TrackId is not null)
        {
            _lastPoll = poll;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Applies manually pasted lyrics for the current track. Returns the status text
    /// the UI should show; on success the lyrics are applied and guarded against
    /// overwrite by a concurrently resolving auto result.
    /// </summary>
    public string ApplyManualLyrics(string lrcText)
    {
        var poll = _lastPoll;
        if (poll?.TrackId is null)
        {
            return "当前没有播放曲目，无法应用歌词";
        }

        var document = _lyricsResolver.ApplyManualLyrics(poll.TrackId, lrcText, DateTime.UtcNow);
        if (document is null)
        {
            return "歌词无效：未找到带时间戳的行";
        }

        _manualApplied = true;
        _lyricsTrackId = poll.TrackId;
        LyricsApplied?.Invoke(this, document);
        return $"已应用到「{poll.Title}」";
    }

    /// <summary>Extrapolated playback position in seconds at the given monotonic reading.</summary>
    public double PositionSecondsAtMonotonic(long monotonicMs)
        => _tracker.PositionSecondsAtMonotonic(monotonicMs);

    /// <summary>Current track duration in seconds (0 when unknown or nothing playing).</summary>
    public double CurrentDurationSeconds
        => _lastPoll is null ? 0 : _lastPoll.DurationRaw * _durationToSecondsScale;

    private Task ApplyTrackAsync(PlayerPoll poll)
    {
        _lastPoll = poll;
        TrackApplied?.Invoke(this, poll);

        if (poll.TrackId is null)
        {
            return Task.CompletedTask;
        }

        var artistText = string.Join(" / ", poll.Artists);
        return ResolveLyricsAsync(new LyricsTrack(poll.TrackId, poll.Title, artistText));
    }

    private async Task ResolveLyricsAsync(LyricsTrack track)
    {
        _lyricsTrackId = track.TrackId;
        _manualApplied = false;
        var ct = PollingToken;
        try
        {
            var resolution = await _lyricsResolver.ResolveAsync(track, DateTime.UtcNow, ct);
            if (ct.IsCancellationRequested || _lyricsTrackId != track.TrackId || _manualApplied)
            {
                return;
            }

            if (resolution.Failed)
            {
                BalloonRequested?.Invoke(this, "歌词获取失败，歌词已隐藏");
                return;
            }

            if (resolution.Document is null)
            {
                BalloonRequested?.Invoke(this, "该曲目暂无歌词");
                return;
            }

            LyricsApplied?.Invoke(this, resolution.Document);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!ct.IsCancellationRequested)
            {
                BalloonRequested?.Invoke(this, "歌词缓存读写失败");
            }
        }
    }
}
