using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Tests;

public sealed class McpIntegrationTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-overlay-mcp", Guid.NewGuid().ToString("N"));

    public McpIntegrationTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public async Task McpTrack_UsesMcpLyrics_AndNeverTheLegacyNeteaseClient()
    {
        var mcp = new StubLyricsClient(LyricsFetchResult.Found("[00:01.00]mcp"));
        var netease = new StubLyricsClient(LyricsFetchResult.Found("[00:01.00]old"));
        var resolver = new LyricsResolver(new LyricCache(_dir, TimeSpan.FromDays(30)), netease, new StubLyricsClient(LyricsFetchResult.NoLyrics), mcp);

        var resolution = await resolver.ResolveAsync(
            new LyricsTrack("42", "t", "a", "netease"), Now, CancellationToken.None);

        Assert.NotNull(resolution.Document);
        Assert.Equal(1, mcp.Calls);
        Assert.Equal(0, netease.Calls);
    }

    [Fact]
    public async Task CacheKey_IncludesSource_SoIdsFromDifferentProvidersDoNotCollide()
    {
        var mcp = new StubLyricsClient(LyricsFetchResult.Found("[00:01.00]mcp"));
        var resolver = new LyricsResolver(
            new LyricCache(_dir, TimeSpan.FromDays(30)),
            new StubLyricsClient(LyricsFetchResult.NoLyrics),
            new StubLyricsClient(LyricsFetchResult.NoLyrics),
            mcp);

        await resolver.ResolveAsync(new LyricsTrack("42", "t", "a", "netease"), Now, CancellationToken.None);
        await resolver.ResolveAsync(new LyricsTrack("42", "t", "a", "local"), Now, CancellationToken.None);

        Assert.Equal(2, mcp.Calls);
    }

    [Fact]
    public async Task LegacyTrack_IgnoresMcpNotApplicable_AndFallsThroughToNetease()
    {
        var mcp = new StubLyricsClient(LyricsFetchResult.NotApplicable);
        var netease = new StubLyricsClient(LyricsFetchResult.Found("[00:01.00]old"));
        var resolver = new LyricsResolver(new LyricCache(_dir, TimeSpan.FromDays(30)), netease, new StubLyricsClient(LyricsFetchResult.NoLyrics), mcp);

        var resolution = await resolver.ResolveAsync(new LyricsTrack("42", "t", "a"), Now, CancellationToken.None);

        Assert.NotNull(resolution.Document);
        Assert.False(resolution.Failed);
        Assert.Equal("old", Assert.Single(resolution.Document.Lines).Text);
    }

    [Fact]
    public async Task McpFailure_StillAllowsLrclibFallback()
    {
        var mcp = new StubLyricsClient(LyricsFetchResult.Failed);
        var lrclib = new StubLyricsClient(LyricsFetchResult.Found("[00:01.00]lrclib"));
        var resolver = new LyricsResolver(
            new LyricCache(_dir, TimeSpan.FromDays(30)),
            new StubLyricsClient(LyricsFetchResult.Failed),
            lrclib,
            mcp);

        var resolution = await resolver.ResolveAsync(new LyricsTrack("42", "t", "a", "local"), Now, CancellationToken.None);

        Assert.False(resolution.Failed);
        Assert.Equal("lrclib", Assert.Single(resolution.Document!.Lines).Text);
    }

    [Fact]
    public async Task Orchestrator_ExplicitPause_StopsExtrapolation()
    {
        var clock = new FakeClock();
        var source = new StubPollSource();
        var tracker = new ProgressTracker(clock);
        var resolver = new LyricsResolver(
            new LyricCache(_dir, TimeSpan.FromDays(30)),
            new StubLyricsClient(LyricsFetchResult.NoLyrics),
            new StubLyricsClient(LyricsFetchResult.NoLyrics));
        var orchestrator = new PollOrchestrator(source, tracker, resolver, clock);

        await orchestrator.HandlePollAsync(new PlayerPoll("1", "t", new[] { "a" }, null, 10, 100, true, "netease"));
        Assert.Equal("netease:1", orchestrator.CurrentPoll!.TrackKey);
        clock.MonotonicMs = 1000;
        Assert.InRange(orchestrator.PositionSecondsAtMonotonic(1000), 10.9, 11.1);

        await orchestrator.HandlePollAsync(new PlayerPoll("1", "t", new[] { "a" }, null, 10, 100, false, "netease"));
        clock.MonotonicMs = 4000;
        Assert.Equal(10, orchestrator.PositionSecondsAtMonotonic(4000), 3);
    }

    [Fact]
    public async Task Orchestrator_NoTrackPoll_ClearsThePreviousTrack()
    {
        var clock = new FakeClock();
        var source = new StubPollSource();
        var tracker = new ProgressTracker(clock);
        var resolver = new LyricsResolver(
            new LyricCache(_dir, TimeSpan.FromDays(30)),
            new StubLyricsClient(LyricsFetchResult.NoLyrics),
            new StubLyricsClient(LyricsFetchResult.NoLyrics));
        var orchestrator = new PollOrchestrator(source, tracker, resolver, clock);

        await orchestrator.HandlePollAsync(new PlayerPoll("1", "t", new[] { "a" }, null, 10, 100, true, "netease"));
        Assert.True(orchestrator.HasTrack);

        await orchestrator.HandlePollAsync(new PlayerPoll(null, "", Array.Empty<string>(), null, 0, 0, false));

        Assert.False(orchestrator.HasTrack);
        Assert.Null(orchestrator.CurrentPoll!.TrackId);
        Assert.True(orchestrator.IsAvailable);
    }

    [Fact]
    public async Task Orchestrator_DurationKeepsScaleOfThePolledSource()
    {
        var clock = new FakeClock();
        var source = new StubPollSource { Scales = PlayerScales.LegacyApi };
        var resolver = new LyricsResolver(
            new LyricCache(_dir, TimeSpan.FromDays(30)),
            new StubLyricsClient(LyricsFetchResult.NoLyrics),
            new StubLyricsClient(LyricsFetchResult.NoLyrics));
        var orchestrator = new PollOrchestrator(source, new ProgressTracker(clock), resolver, clock);

        await orchestrator.HandlePollAsync(new PlayerPoll("1", "t", new[] { "a" }, null, 10, 240000, true));
        Assert.Equal(240, orchestrator.CurrentDurationSeconds, 3);

        // Auto switched to MCP while the last successful poll came from the legacy API.
        source.Scales = PlayerScales.Mcp;
        Assert.Equal(240, orchestrator.CurrentDurationSeconds, 3);
    }

    [Fact]
    public void ConfigNormalize_FillsAndClampsYesPlayMusicSettings()
    {
        var config = new AppConfig
        {
            YesPlayMusicMcpPort = 0,
            YesPlayMusicMcpToken = null!,
            YesPlayMusicMode = (YesPlayMusicMode)99,
            Version = 1,
        };

        ConfigStore.Normalize(config);

        Assert.Equal(18888, config.YesPlayMusicMcpPort);
        Assert.Equal("", config.YesPlayMusicMcpToken);
        Assert.Equal(YesPlayMusicMode.Auto, config.YesPlayMusicMode);
        Assert.Equal(AppConfig.CurrentVersion, config.Version);
        Assert.Equal(2, AppConfig.CurrentVersion);
    }

    [Fact]
    public void ConfigNormalize_KeepsCustomPort()
    {
        var config = new AppConfig { YesPlayMusicMcpPort = 19000, YesPlayMusicMode = YesPlayMusicMode.Mcp };
        ConfigStore.Normalize(config);
        Assert.Equal(19000, config.YesPlayMusicMcpPort);
        Assert.Equal(YesPlayMusicMode.Mcp, config.YesPlayMusicMode);
    }

    private sealed class StubLyricsClient : ILyricsClient
    {
        private readonly LyricsFetchResult _result;

        public StubLyricsClient(LyricsFetchResult result) => _result = result;

        public int Calls { get; private set; }

        public Task<LyricsFetchResult> GetLyricsAsync(LyricsTrack track, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_result);
        }
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }

    private sealed class StubPollSource : IPlayerPollSource
    {
        public PlayerSourceStatus Status => PlayerSourceStatus.Connected;

        public PlayerScales Scales { get; set; } = PlayerScales.Mcp;

        public Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken) => Task.FromResult<PlayerPoll?>(null);
    }
}