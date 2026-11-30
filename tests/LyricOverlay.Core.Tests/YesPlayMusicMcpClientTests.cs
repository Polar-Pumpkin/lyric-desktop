using System.Net;
using System.Net.Http;
using System.Text.Json;
using LyricOverlay.Core.YesPlayMusic.Mcp;
using static LyricOverlay.Core.Tests.HttpTestHelpers;

namespace LyricOverlay.Core.Tests;

public sealed class YesPlayMusicMcpClientTests
{
    private static HttpResponseMessage InitializeResponse(string sessionId)
    {
        var response = JsonResponse("""{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-03-26"}}""");
        response.Headers.Add("Mcp-Session-Id", sessionId);
        return response;
    }

    private static HttpResponseMessage ToolResponse(string payloadJson)
    {
        var envelope = new
        {
            jsonrpc = "2.0",
            id = 2,
            result = new { content = new[] { new { type = "text", text = payloadJson } } },
        };
        return JsonResponse(JsonSerializer.Serialize(envelope));
    }

    [Fact]
    public async Task CallToolAsync_InitializesOnce_ReusesSession_AndUnwrapsPayload()
    {
        var bodies = new List<string>();
        var sessions = new List<string?>();
        var handler = new FakeHttpMessageHandler(async request =>
        {
            var body = await request.Content!.ReadAsStringAsync();
            bodies.Add(body);
            sessions.Add(request.Headers.TryGetValues("Mcp-Session-Id", out var values) ? values.Single() : null);
            using var document = JsonDocument.Parse(body);
            return document.RootElement.GetProperty("method").GetString() == "initialize"
                ? InitializeResponse("sess-1")
                : ToolResponse("""{"playing":true,"position":12.5}""");
        });
        var client = new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings());

        var first = await client.CallToolAsync("get_now_playing", null, CancellationToken.None);
        var second = await client.CallToolAsync("get_now_playing", null, CancellationToken.None);

        Assert.Equal(McpToolOutcome.Success, first.Outcome);
        Assert.True(first.Payload!.Value.GetProperty("playing").GetBoolean());
        Assert.Equal(12.5, first.Payload.Value.GetProperty("position").GetDouble());
        Assert.Equal(McpToolOutcome.Success, second.Outcome);
        Assert.Equal(3, bodies.Count);
        Assert.Null(sessions[0]);
        Assert.Equal("sess-1", sessions[1]);
        Assert.Equal("sess-1", sessions[2]);
        Assert.Contains("2025-03-26", bodies[0]);
        Assert.True(client.IsConnected);
    }

    [Fact]
    public async Task CallToolAsync_SessionExpired_ReinitializesAndRetriesOnce()
    {
        var initializeCount = 0;
        var toolCount = 0;
        var handler = new FakeHttpMessageHandler(async request =>
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (document.RootElement.GetProperty("method").GetString() == "initialize")
            {
                initializeCount++;
                return InitializeResponse($"sess-{initializeCount}");
            }

            toolCount++;
            return toolCount == 1
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : ToolResponse("""{"playing":false}""");
        });
        var client = new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings());

        var result = await client.CallToolAsync("get_now_playing", null, CancellationToken.None);

        Assert.Equal(McpToolOutcome.Success, result.Outcome);
        Assert.Equal(2, initializeCount);
        Assert.Equal(2, toolCount);
    }

    [Fact]
    public async Task CallToolAsync_Unauthorized_ReportsUnauthorized()
    {
        var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var client = new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings(Token: "bad"));

        var result = await client.CallToolAsync("get_now_playing", null, CancellationToken.None);

        Assert.Equal(McpToolOutcome.Unauthorized, result.Outcome);
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task CallToolAsync_ToolError_SurfacesServerText()
    {
        var handler = new FakeHttpMessageHandler(async request =>
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (document.RootElement.GetProperty("method").GetString() == "initialize")
            {
                return InitializeResponse("sess-1");
            }

            return JsonResponse("""{"jsonrpc":"2.0","id":2,"result":{"isError":true,"content":[{"type":"text","text":"no active track"}]}}""");
        });
        var client = new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings());

        var result = await client.CallToolAsync("get_lyrics", null, CancellationToken.None);

        Assert.Equal(McpToolOutcome.ToolError, result.Outcome);
        Assert.Equal("no active track", result.Error);
    }

    [Fact]
    public async Task ProbeHealthAsync_DistinguishesYesPlayMusicFromOtherServers()
    {
        var yes = new YesPlayMusicMcpClient(
            new HttpClient(new FakeHttpMessageHandler(_ => JsonResponse("""{"ok":true,"app":"yesplaymusic"}"""))),
            () => new McpConnectionSettings());
        var other = new YesPlayMusicMcpClient(
            new HttpClient(new FakeHttpMessageHandler(_ => JsonResponse("""{"ok":true,"app":"something"}"""))),
            () => new McpConnectionSettings());
        var down = new YesPlayMusicMcpClient(
            new HttpClient(new FakeHttpMessageHandler(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException("refused")))),
            () => new McpConnectionSettings());

        Assert.Equal(McpHealth.Ok, await yes.ProbeHealthAsync(CancellationToken.None));
        Assert.Equal(McpHealth.NotYesPlayMusic, await other.ProbeHealthAsync(CancellationToken.None));
        Assert.Equal(McpHealth.Unreachable, await down.ProbeHealthAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CallToolAsync_SettingsChanged_ReinitializesOnNewEndpoint()
    {
        var port = 18888;
        var initializeCount = 0;
        var toolPorts = new List<int>();
        var toolSessions = new List<string?>();
        var handler = new FakeHttpMessageHandler(async request =>
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (document.RootElement.GetProperty("method").GetString() == "initialize")
            {
                initializeCount++;
                return InitializeResponse($"sess-{initializeCount}");
            }

            toolPorts.Add(request.RequestUri!.Port);
            toolSessions.Add(request.Headers.TryGetValues("Mcp-Session-Id", out var values) ? values.Single() : null);
            return ToolResponse("""{"playing":false}""");
        });
        var client = new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings(port));

        await client.CallToolAsync("get_now_playing", null, CancellationToken.None);
        port = 19000;
        await client.CallToolAsync("get_now_playing", null, CancellationToken.None);

        Assert.Equal(2, initializeCount);
        Assert.Equal(new[] { 18888, 19000 }, toolPorts);
        Assert.Equal(new[] { "sess-1", "sess-2" }, toolSessions);
    }

    [Fact]
    public async Task CallToolAsync_DoesNotSendOriginHeader_AndSendsBearerToken()
    {
        string? origin = null;
        string? authorization = null;
        var capture = new FakeHttpMessageHandler(request =>
        {
            origin = request.Headers.Contains("Origin") ? "present" : "absent";
            authorization = request.Headers.Authorization?.ToString();
            return InitializeResponse("sess-1");
        });
        var client = new YesPlayMusicMcpClient(
            new HttpClient(capture), () => new McpConnectionSettings(18888, "tok-123"));

        await client.CallToolAsync("get_now_playing", null, CancellationToken.None);

        Assert.Equal("absent", origin);
        Assert.Equal("Bearer tok-123", authorization);
    }
}