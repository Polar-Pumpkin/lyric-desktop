using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;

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
    private readonly IPlayerPollSource _source;
    private readonly ProgressTracker _tracker;
    private readonly LyricsResolver _lyricsResolver;
    private readonly IClock _clock;

    private CancellationTokenSource? _cts;
    private bool _initialPolled;
    private bool _ypmAvailable;
    private PlayerPoll? _lastPoll;
    private PlayerScales _lastPollScales = PlayerScales.LegacyApi;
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

    /// <summary>Whether a track is loaded and advancing (reported by MCP, inferred from position otherwise).</summary>
    public bool IsPlaying => HasTrack && _tracker.IsPlaying;

    /// <summary>Why the last poll did or did not yield a snapshot; used for availability messages.</summary>
    public PlayerSourceStatus SourceStatus => _source.Status;

    public CancellationToken PollingToken => _cts?.Token ?? CancellationToken.None;

    public PollOrchestrator(
        IPlayerPollSource source,
        ProgressTracker tracker,
        LyricsResolver lyricsResolver,
        IClock clock)
    {
        _source = source;
        _tracker = tracker;
        _lyricsResolver = lyricsResolver;
        _clock = clock;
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
        var poll = await _source.GetPlayerAsync(ct);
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
            BalloonRequested?.Invoke(this, DescribeUnavailable());
            return Task.CompletedTask;
        }

        var recovered = !_ypmAvailable;
        if (recovered)
        {
            _ypmAvailable = true;
            AvailabilityChanged?.Invoke(this, true);
            BalloonRequested?.Invoke(this, "YesPlayMusic 已连接");
        }

        var snapshot = new PlaybackSnapshot(poll.TrackKey, poll.PositionRaw, _clock.MonotonicMs);
        var update = _tracker.Update(snapshot, poll.IsPlaying);
        if (update.TrackChanged || recovered)
        {
            return ApplyTrackAsync(poll);
        }

        // MCP reports "connected but nothing playing" as a non-null poll with a null track id;
        // storing it (rather than keeping the previous track) lets the UI clear stale content.
        _lastPoll = poll;
        _lastPollScales = _source.Scales;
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

        var document = _lyricsResolver.ApplyManualLyrics(poll.TrackKey!, lrcText, DateTime.UtcNow);
        if (document is null)
        {
            return "歌词无效：未找到带时间戳的行";
        }

        _manualApplied = true;
        _lyricsTrackId = poll.TrackKey;
        LyricsApplied?.Invoke(this, document);
        return $"已应用到「{poll.Title}」";
    }

    /// <summary>Extrapolated playback position in seconds at the given monotonic reading.</summary>
    public double PositionSecondsAtMonotonic(long monotonicMs)
        => _tracker.PositionSecondsAtMonotonic(monotonicMs);

    /// <summary>Current track duration in seconds (0 when unknown or nothing playing).</summary>
    public double CurrentDurationSeconds
        => _lastPoll is null ? 0 : _lastPoll.DurationRaw * _lastPollScales.DurationToSeconds;

    private Task ApplyTrackAsync(PlayerPoll poll)
    {
        _lastPoll = poll;
        // Cache the scale alongside the poll: AutoPlayerPollSource may switch backends
        // (ms-based legacy vs seconds-based MCP) before the next successful poll.
        _lastPollScales = _source.Scales;
        TrackApplied?.Invoke(this, poll);

        if (poll.TrackId is null)
        {
            return Task.CompletedTask;
        }

        var artistText = string.Join(" / ", poll.Artists);
        return ResolveLyricsAsync(new LyricsTrack(poll.TrackId, poll.Title, artistText, poll.Source));
    }

    private async Task ResolveLyricsAsync(LyricsTrack track)
    {
        var lyricsKey = track.CacheKey;
        _lyricsTrackId = lyricsKey;
        _manualApplied = false;
        var ct = PollingToken;
        try
        {
            var resolution = await _lyricsResolver.ResolveAsync(track, DateTime.UtcNow, ct);
            if (ct.IsCancellationRequested || _lyricsTrackId != lyricsKey || _manualApplied)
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

    private string DescribeUnavailable() => _source.Status switch
    {
        PlayerSourceStatus.Unauthorized =>
            "YesPlayMusic 3.0 需要访问令牌：请在 设置 → MCP 填写 Token 后重试",
        PlayerSourceStatus.Error =>
            "已连接 YesPlayMusic，但读取播放状态失败；3.0 需在 设置 → MCP 开启本地服务（默认 18888）",
        _ =>
            "YesPlayMusic 未运行，歌词元素已隐藏；3.0 需在 设置 → MCP 开启本地服务（默认 18888）",
    };
}
