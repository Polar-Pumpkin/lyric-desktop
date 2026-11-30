using System.Net;
using System.Net.Http;
using System.Text.Json;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.YesPlayMusic;
using LyricOverlay.Core.YesPlayMusic.Mcp;
using static LyricOverlay.Core.Tests.HttpTestHelpers;

namespace LyricOverlay.Core.Tests;

public sealed class McpPlayerSourceTests
{
    private const string Snapshot = """
        {"playing":true,"position":12.5,"duration":240.25,"hasLyrics":true,
         "track":{"title":"海阔天空","artist":"Beyond","album":"乐与怒","duration":240,
                  "source":"netease","id":"347230","albumId":"12345"}}
        """;

    private static HttpResponseMessage McpTextResponse(string payloadJson)
    {
        var envelope = new
        {
            jsonrpc = "2.0",
            id = 2,
            result = new { content = new[] { new { type = "text", text = payloadJson } } },
        };
        return JsonResponse(JsonSerializer.Serialize(envelope));
    }

    private static YesPlayMusicMcpClient MakeClient(
        Func<HttpRequestMessage, HttpResponseMessage?>? toolResponse = null)
    {
        var handler = new FakeHttpMessageHandler(async request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return JsonResponse("""{"ok":true,"app":"yesplaymusic"}""");
            }

            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (document.RootElement.GetProperty("method").GetString() == "initialize")
            {
                var init = JsonResponse("""{"jsonrpc":"2.0","id":1,"result":{}}""");
                init.Headers.Add("Mcp-Session-Id", "sess");
                return init;
            }

            var custom = toolResponse?.Invoke(request);
            if (custom is not null)
            {
                return custom;
            }

            return McpTextResponse(Snapshot);
        });
        return new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings());
    }

    [Fact]
    public async Task GetPlayerAsync_MapsMcpSnapshot_InSeconds_WithSourcePrefixedKey()
    {
        var source = new McpPlayerPollSource(MakeClient());

        var poll = await source.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal("347230", poll.TrackId);
        Assert.Equal("netease", poll.Source);
        Assert.Equal("netease:347230", poll.TrackKey);
        Assert.Equal("海阔天空", poll.Title);
        Assert.Equal(new[] { "Beyond" }, poll.Artists);
        Assert.Null(poll.PicUrl);
        Assert.Equal(12.5, poll.PositionRaw);
        Assert.Equal(240.25, poll.DurationRaw);
        Assert.True(poll.IsPlaying);
        Assert.Equal(PlayerSourceStatus.Connected, source.Status);
        Assert.Equal(PlayerScales.Mcp, source.Scales);
    }

    [Fact]
    public async Task GetPlayerAsync_UsesImageUrl_WhenUpstreamProvidesIt()
    {
        var source = new McpPlayerPollSource(MakeClient(_ => McpTextResponse(
            """{"playing":true,"position":1,"duration":10,"track":{"title":"t","artist":"a","source":"netease","id":"1","imageUrl":"https://example.test/cover.jpg"}}""")));

        var poll = await source.GetPlayerAsync(CancellationToken.None);

        Assert.Equal("https://example.test/cover.jpg", poll!.PicUrl);
    }

    [Fact]
    public async Task GetPlayerAsync_WithoutTrack_ReturnsPollWithNullTrackId()
    {
        var source = new McpPlayerPollSource(MakeClient(_ => McpTextResponse("{\"playing\":false}")));

        var poll = await source.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Null(poll.TrackId);
        Assert.False(poll.IsPlaying);
    }

    [Fact]
    public async Task GetPlayerAsync_EmptyTrackObject_IsTreatedAsNoTrack()
    {
        var source = new McpPlayerPollSource(MakeClient(_ => McpTextResponse(
            """{"playing":false,"position":0,"duration":0,"track":{"title":"","duration":0}}""")));

        var poll = await source.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Null(poll.TrackId);
        Assert.Null(poll.TrackKey);
        Assert.False(poll.IsPlaying);
        Assert.Equal(PlayerSourceStatus.Connected, source.Status);
    }

    [Fact]
    public async Task GetPlayerAsync_Unauthorized_ReportsUnauthorized()
    {
        var source = new McpPlayerPollSource(MakeClient(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)));

        var poll = await source.GetPlayerAsync(CancellationToken.None);

        Assert.Null(poll);
        Assert.Equal(PlayerSourceStatus.Unauthorized, source.Status);
    }

    [Fact]
    public async Task Auto_LegacyAnswers_UsesLegacyAndNeverProbesMcp()
    {
        var healthCalls = 0;
        var legacy = new StubSource
        {
            Poll = () => new PlayerPoll("1", "t", new[] { "a" }, "http://cover", 10, 200),
            Status = PlayerSourceStatus.Connected,
        };
        var mcp = new StubSource();
        var client = new YesPlayMusicMcpClient(
            new HttpClient(new FakeHttpMessageHandler(request =>
            {
                healthCalls++;
                return JsonResponse("""{"ok":true,"app":"yesplaymusic"}""");
            })),
            () => new McpConnectionSettings());
        var auto = new AutoPlayerPollSource(legacy, mcp, client, () => YesPlayMusicMode.Auto, new FakeClock());

        var poll = await auto.GetPlayerAsync(CancellationToken.None);

        Assert.Equal("1", poll!.TrackId);
        Assert.Equal(PlayerScales.LegacyApi, auto.Scales);
        Assert.Equal(0, healthCalls);
        Assert.Equal(0, mcp.Calls);
    }

    [Fact]
    public async Task Auto_LegacyDown_FallsBackToMcp()
    {
        var legacy = new StubSource { Status = PlayerSourceStatus.NotRunning };
        var mcp = new StubSource
        {
            Poll = () => new PlayerPoll("2", "t", new[] { "a" }, null, 5, 100, true, "netease"),
            Status = PlayerSourceStatus.Connected,
            Scales = PlayerScales.Mcp,
        };
        var auto = new AutoPlayerPollSource(
            legacy, mcp, MakeClient(), () => YesPlayMusicMode.Auto, new FakeClock());

        var poll = await auto.GetPlayerAsync(CancellationToken.None);

        Assert.Equal("2", poll!.TrackId);
        Assert.Equal(PlayerScales.Mcp, auto.Scales);
        Assert.Equal(1, legacy.Calls);
        Assert.Equal(1, mcp.Calls);
    }

    [Fact]
    public async Task Auto_HealthProbe_IsCached()
    {
        var legacy = new StubSource { Status = PlayerSourceStatus.NotRunning };
        var mcp = new StubSource { Status = PlayerSourceStatus.Error };
        var healthCalls = 0;
        var client = new YesPlayMusicMcpClient(
            new HttpClient(new FakeHttpMessageHandler(_ =>
            {
                healthCalls++;
                return JsonResponse("""{"ok":true,"app":"yesplaymusic"}""");
            })),
            () => new McpConnectionSettings());
        var clock = new FakeClock();
        var auto = new AutoPlayerPollSource(legacy, mcp, client, () => YesPlayMusicMode.Auto, clock);

        await auto.GetPlayerAsync(CancellationToken.None);
        await auto.GetPlayerAsync(CancellationToken.None);
        clock.MonotonicMs += 10_001;
        await auto.GetPlayerAsync(CancellationToken.None);

        Assert.Equal(2, healthCalls);
    }

    [Fact]
    public async Task Auto_ForcedMode_SkipsTheOtherSource()
    {
        var legacy = new StubSource();
        var mcp = new StubSource { Poll = () => new PlayerPoll("2", "t", Array.Empty<string>(), null, 1, 2) };
        var auto = new AutoPlayerPollSource(legacy, mcp, MakeClient(), () => YesPlayMusicMode.Mcp, new FakeClock());

        await auto.GetPlayerAsync(CancellationToken.None);

        Assert.Equal(0, legacy.Calls);
        Assert.Equal(1, mcp.Calls);
    }

    [Fact]
    public async Task Auto_SwitchFromForcedMcp_RetriesLegacyImmediately()
    {
        var mode = YesPlayMusicMode.Mcp;
        var legacy = new StubSource
        {
            Poll = () => new PlayerPoll("1", "legacy", Array.Empty<string>(), null, 1, 2),
            Status = PlayerSourceStatus.Connected,
        };
        var mcp = new StubSource
        {
            Poll = () => new PlayerPoll("2", "mcp", Array.Empty<string>(), null, 1, 2),
            Status = PlayerSourceStatus.Connected,
        };
        var auto = new AutoPlayerPollSource(legacy, mcp, MakeClient(), () => mode, new FakeClock());

        await auto.GetPlayerAsync(CancellationToken.None);
        mode = YesPlayMusicMode.Auto;
        var poll = await auto.GetPlayerAsync(CancellationToken.None);

        Assert.Equal("1", poll!.TrackId);
        Assert.Equal(1, legacy.Calls);
    }

    [Fact]
    public async Task Auto_ThreeMcpFailures_RetriesLegacy()
    {
        var legacy = new StubSource { Status = PlayerSourceStatus.NotRunning };
        var mcp = new StubSource { Status = PlayerSourceStatus.Error };
        var auto = new AutoPlayerPollSource(
            legacy, mcp, MakeClient(), () => YesPlayMusicMode.Auto, new FakeClock());

        await auto.GetPlayerAsync(CancellationToken.None);
        await auto.GetPlayerAsync(CancellationToken.None);
        await auto.GetPlayerAsync(CancellationToken.None);

        Assert.True(legacy.Calls >= 2);
    }

    [Fact]
    public async Task Auto_UnauthorizedMcpStatus_IsExposed()
    {
        var legacy = new StubSource { Status = PlayerSourceStatus.NotRunning };
        var client = MakeClient(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var mcp = new McpPlayerPollSource(client);
        var auto = new AutoPlayerPollSource(legacy, mcp, client, () => YesPlayMusicMode.Auto, new FakeClock());

        await auto.GetPlayerAsync(CancellationToken.None);

        Assert.Equal(PlayerSourceStatus.Unauthorized, auto.Status);
    }

    private sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; }
    }

    private sealed class StubSource : IPlayerPollSource
    {
        public Func<PlayerPoll?> Poll { get; set; } = () => null;
        public PlayerSourceStatus Status { get; set; } = PlayerSourceStatus.NotRunning;
        public PlayerScales Scales { get; set; } = PlayerScales.LegacyApi;
        public int Calls { get; private set; }

        public Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Poll());
        }
    }
}