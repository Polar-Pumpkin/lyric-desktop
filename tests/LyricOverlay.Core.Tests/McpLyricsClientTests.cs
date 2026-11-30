using System.Text.Json;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.YesPlayMusic.Mcp;

namespace LyricOverlay.Core.Tests;

public sealed class McpLyricsClientTests
{
    [Fact]
    public async Task GetLyrics_ReturnsFound_ForTheRealPayloadShape()
    {
        var payload = new
        {
            source = "netease",
            id = "347230",
            lrc = "[00:01.00]海阔天空",
            translation = "[00:01.00]Vast sky",
        };

        var client = new YesPlayMusicMcpLyricsClient(CreateMcpClient(payload));

        var result = await client.GetLyricsAsync(
            new LyricsTrack("347230", "海阔天空", "Beyond", "netease"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:01.00]海阔天空", result.LrcText);
        Assert.Equal("[00:01.00]Vast sky", result.TranslationText);
    }

    [Fact]
    public async Task GetLyrics_EmptyLrc_IsNoLyrics()
    {
        var payload = new { source = "local", id = "1", lrc = "" };
        var client = new YesPlayMusicMcpLyricsClient(CreateMcpClient(payload));

        var result = await client.GetLyricsAsync(
            new LyricsTrack("1", "t", "a", "local"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyrics_ExplicitOkFalse_IsNoLyrics()
    {
        var payload = new { ok = false, source = "local", id = "1" };
        var client = new YesPlayMusicMcpLyricsClient(CreateMcpClient(payload));

        var result = await client.GetLyricsAsync(
            new LyricsTrack("1", "t", "a", "local"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyrics_LegacyTrack_IsNotApplicable_AndDoesNotCallTheServer()
    {
        var calls = 0;
        var handler = new FakeHttpMessageHandler(_ =>
        {
            calls++;
            return HttpTestHelpers.JsonResponse("{}");
        });
        var client = new YesPlayMusicMcpLyricsClient(
            new YesPlayMusicMcpClient(new HttpClient(handler), () => new McpConnectionSettings()));

        var result = await client.GetLyricsAsync(new LyricsTrack("1", "t", "a"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NotApplicable, result.Status);
        Assert.Equal(0, calls);
    }

    private static YesPlayMusicMcpClient CreateMcpClient(object lyricsPayload)
    {
        var handler = new FakeHttpMessageHandler(async request =>
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync();
            if (body.Contains("\"initialize\"", StringComparison.Ordinal))
            {
                var response = HttpTestHelpers.JsonResponse("{}");
                response.Headers.Add("Mcp-Session-Id", "sess-lyrics");
                return response;
            }

            if (body.Contains("\"get_lyrics\"", StringComparison.Ordinal))
            {
                var payloadJson = JsonSerializer.Serialize(lyricsPayload);
                var envelope = JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 2,
                    result = new
                    {
                        content = new[] { new { type = "text", text = payloadJson } },
                    },
                });
                return HttpTestHelpers.JsonResponse(envelope);
            }

            return HttpTestHelpers.JsonResponse("{}");
        });

        return new YesPlayMusicMcpClient(
            new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:18888/health") },
            () => new McpConnectionSettings());
    }
}