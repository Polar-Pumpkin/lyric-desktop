using System.Net;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.YesPlayMusic;
using static LyricOverlay.Core.Tests.HttpTestHelpers;

namespace LyricOverlay.Core.Tests;

public sealed class PollOrchestratorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-overlay-orchestrator-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();

    private Func<HttpRequestMessage, Task<HttpResponseMessage>> _neteaseHandler = _ => Task.FromResult(JsonResponse("""{ "code": 200, "lrc": { "lyric": "" } }"""));
    private Func<HttpRequestMessage, Task<HttpResponseMessage>> _lrclibHandler = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

    private PollOrchestrator MakeOrchestrator()
    {
        var inner = new FakeHttpMessageHandler(request =>
            request.RequestUri!.Host == "127.0.0.1" ? _neteaseHandler(request) : _lrclibHandler(request));
        var http = new HttpClient(inner) { BaseAddress = new Uri(PlayerApiClient.DefaultBaseAddress) };
        var cache = new LyricCache(_dir, TimeSpan.FromDays(30));
        var tracker = new ProgressTracker(_clock);
        var resolver = new LyricsResolver(cache, new NeteaseLyricsClient(http), new LrclibLyricsClient(http));
        return new PollOrchestrator(
            new PlayerApiClient(http), tracker, resolver, _clock, durationToSecondsScale: 0.001);
    }

    private PlayerPoll Poll(string? trackId, double position = 10, double duration = 2000, string title = "歌")
        => new(trackId, title, new[] { "Artist" }, null, position, duration);

    private void SetNeteaseFound(string lrcText) => _neteaseHandler = _ => Task.FromResult(JsonResponse($$"""{"code": 200, "lrc": { "lyric": "{{lrcText}}" } }"""));

    [Fact]
    public async Task NullPoll_FirstTime_ReportsUnavailableAndHides()
    {
        var orchestrator = MakeOrchestrator();
        var availability = new List<bool>();
        var balloons = new List<string>();
        orchestrator.AvailabilityChanged += (_, value) => availability.Add(value);
        orchestrator.BalloonRequested += (_, message) => balloons.Add(message);

        await orchestrator.HandlePollAsync(null);
        await orchestrator.HandlePollAsync(null);

        Assert.False(orchestrator.IsAvailable);
        Assert.Null(orchestrator.CurrentPoll);
        Assert.False(orchestrator.HasTrack);
        Assert.Equal(new[] { false }, availability);
        Assert.Single(balloons);
        Assert.Contains("未运行", balloons[0]);
    }

    [Fact]
    public async Task TrackPoll_FirstTime_RaisesTrackAppliedThenLyricsApplied()
    {
        var orchestrator = MakeOrchestrator();
        SetNeteaseFound("[00:10.00]海阔天空");
        PlayerPoll? applied = null;
        LyricsDocument? document = null;
        orchestrator.TrackApplied += (_, poll) => applied = poll;
        orchestrator.LyricsApplied += (_, doc) => document = doc;

        await orchestrator.HandlePollAsync(Poll("t1"));

        Assert.True(orchestrator.IsAvailable);
        Assert.Equal("t1", orchestrator.CurrentPoll!.TrackId);
        Assert.True(orchestrator.HasTrack);
        Assert.Equal("t1", applied!.TrackId);
        Assert.NotNull(document);
        Assert.Equal("海阔天空", Assert.Single(document.Lines).Text);
    }

    [Fact]
    public async Task SameTrackRepeatedPoll_DoesNotReapply()
    {
        var orchestrator = MakeOrchestrator();
        SetNeteaseFound("[00:10.00]x");
        var trackAppliedCount = 0;
        var lyricsAppliedCount = 0;
        orchestrator.TrackApplied += (_, _) => trackAppliedCount++;
        orchestrator.LyricsApplied += (_, _) => lyricsAppliedCount++;

        await orchestrator.HandlePollAsync(Poll("t1"));
        _clock.MonotonicMs += 1_000;
        await orchestrator.HandlePollAsync(Poll("t1", position: 11));

        Assert.Equal(1, trackAppliedCount);
        Assert.Equal(1, lyricsAppliedCount);
    }

    [Fact]
    public async Task TrackChange_ReappliesAndResolvesNewTrack()
    {
        var orchestrator = MakeOrchestrator();
        SetNeteaseFound("[00:10.00]one");
        var applied = new List<string?>();
        var lyrics = new List<string>();
        orchestrator.TrackApplied += (_, poll) => applied.Add(poll?.TrackId);
        orchestrator.LyricsApplied += (_, doc) => lyrics.Add(doc.Lines[0].Text);

        await orchestrator.HandlePollAsync(Poll("t1"));
        SetNeteaseFound("[00:20.00]two");
        _clock.MonotonicMs += 1_000;
        await orchestrator.HandlePollAsync(Poll("t2"));

        Assert.Equal(new string?[] { "t1", "t2" }, applied);
        Assert.Equal(new[] { "one", "two" }, lyrics);
    }

    [Fact]
    public async Task ResolutionFailed_RaisesBalloonButNoLyrics()
    {
        var orchestrator = MakeOrchestrator();
        _neteaseHandler = _ => throw new HttpRequestException("connection refused");
        _lrclibHandler = _ => throw new HttpRequestException("connection refused");
        var balloons = new List<string>();
        LyricsDocument? document = null;
        orchestrator.BalloonRequested += (_, message) => balloons.Add(message);
        orchestrator.LyricsApplied += (_, doc) => document = doc;

        await orchestrator.HandlePollAsync(Poll("t1"));

        Assert.Null(document);
        Assert.Contains(balloons, message => message.Contains("获取失败"));
    }

    [Fact]
    public async Task AuthoritativeNoLyrics_RaisesBalloonButNoLyrics()
    {
        var orchestrator = MakeOrchestrator();
        var balloons = new List<string>();
        LyricsDocument? document = null;
        orchestrator.BalloonRequested += (_, message) => balloons.Add(message);
        orchestrator.LyricsApplied += (_, doc) => document = doc;

        await orchestrator.HandlePollAsync(Poll("t1"));

        Assert.Null(document);
        Assert.Contains(balloons, message => message.Contains("暂无歌词"));
    }

    [Fact]
    public async Task StaleResolution_IsDiscardedWhenTrackMovesOn()
    {
        var orchestrator = MakeOrchestrator();
        var first = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lyrics = new List<string>();
        orchestrator.LyricsApplied += (_, doc) => lyrics.Add(doc.Lines[0].Text);
        _neteaseHandler = request =>
            request.RequestUri!.PathAndQuery.Contains("id=t1") ? first.Task : second.Task;

        var trackA = orchestrator.HandlePollAsync(Poll("t1"));
        var trackB = orchestrator.HandlePollAsync(Poll("t2"));

        second.SetResult(JsonResponse("""{ "code": 200, "lrc": { "lyric": "[00:10.00]B" } }"""));
        await trackB;
        first.SetResult(JsonResponse("""{ "code": 200, "lrc": { "lyric": "[00:10.00]A" } }"""));
        await trackA;

        Assert.Equal(new[] { "B" }, lyrics);
    }

    [Fact]
    public async Task ManualLyricsWithoutTrack_ReturnsErrorAndNoEvents()
    {
        var orchestrator = MakeOrchestrator();
        LyricsDocument? document = null;
        orchestrator.LyricsApplied += (_, doc) => document = doc;

        var status = orchestrator.ApplyManualLyrics("[00:10.00]x");

        Assert.Contains("没有播放曲目", status);
        Assert.Null(document);
    }

    [Fact]
    public async Task ManualLyrics_AppliesAndGuardsAgainstAutoResolution()
    {
        var orchestrator = MakeOrchestrator();
        var blocked = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _neteaseHandler = _ => blocked.Task;
        LyricsDocument? document = null;
        orchestrator.LyricsApplied += (_, doc) => document = doc;

        var resolution = orchestrator.HandlePollAsync(Poll("t1"));
        var status = orchestrator.ApplyManualLyrics("[00:20.00]manual");
        blocked.SetResult(JsonResponse("""{ "code": 200, "lrc": { "lyric": "[00:10.00]auto" } }"""));
        await resolution;

        Assert.Contains("已应用", status);
        Assert.NotNull(document);
        Assert.Equal("manual", Assert.Single(document.Lines).Text);
    }

    [Fact]
    public async Task DurationScale_ConvertsRawDurationToSeconds()
    {
        var orchestrator = MakeOrchestrator();
        await orchestrator.HandlePollAsync(Poll("t1", duration: 2_500));

        Assert.Equal(2.5, orchestrator.CurrentDurationSeconds, 3);
    }

    [Fact]
    public async Task PositionSeconds_DelegatesToTracker()
    {
        var orchestrator = MakeOrchestrator();
        _clock.MonotonicMs = 0;
        await orchestrator.HandlePollAsync(Poll("t1", position: 10));
        _clock.MonotonicMs = 500;

        Assert.Equal(10.5, orchestrator.PositionSecondsAtMonotonic(_clock.MonotonicMs), 3);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }
}
