using System.Net;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Tests;

public sealed class NeteaseLyricsClientTests
{
    [Fact]
    public async Task GetLyricsAsync_TypicalResponse_ReturnsLrcAndTranslation()
    {
        var client = MakeClient(request =>
        {
            Assert.Equal("/api/lyric?id=123456", request.RequestUri!.PathAndQuery);
            return JsonResponse("""
                {
                  "code": 200,
                  "lrc": { "version": 5, "lyric": "[00:10.00]海阔天空" },
                  "tlyric": { "version": 5, "lyric": "[00:10.00]Boundless oceans" }
                }
                """);
        });

        var result = await client.GetLyricsAsync("123456", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("[00:10.00]海阔天空", result.LrcText);
        Assert.Equal("[00:10.00]Boundless oceans", result.TranslationText);
    }

    [Fact]
    public async Task GetLyricsAsync_NoLyricFlag_ReturnsEmptyResult()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "nolyric": true }"""));

        var result = await client.GetLyricsAsync("1", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("", result.LrcText);
        Assert.Equal("", result.TranslationText);
    }

    [Fact]
    public async Task GetLyricsAsync_UncollectedFlag_ReturnsEmptyResult()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "uncollected": true }"""));

        var result = await client.GetLyricsAsync("1", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_LrcMissing_ReturnsNull()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "tlyric": { "lyric": "x" } }"""));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_LrcNull_ReturnsNull()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": null }"""));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_LyricFieldNull_ReturnsNull()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": { "lyric": null } }"""));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_TlyricMissing_YieldsEmptyTranslation()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": { "lyric": "[00:00.00]x" } }"""));

        var result = await client.GetLyricsAsync("1", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("[00:00.00]x", result.LrcText);
        Assert.Equal("", result.TranslationText);
    }

    [Fact]
    public async Task GetLyricsAsync_NonSuccessCode_ReturnsNull()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 404 }"""));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_NonSuccessStatus_ReturnsNull()
    {
        var client = MakeClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_MalformedJson_ReturnsNull()
    {
        var client = MakeClient(_ => JsonResponse("{ not json"));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_ConnectionFailure_ReturnsNull()
    {
        var client = MakeClient(_ => throw new HttpRequestException("connection refused"));

        Assert.Null(await client.GetLyricsAsync("1", CancellationToken.None));
    }

    [Fact]
    public async Task GetLyricsAsync_ExternalCancellation_Propagates()
    {
        var client = MakeClient(_ => throw new HttpRequestException("unreachable"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await client.GetLyricsAsync("1", cts.Token));
    }

    private static NeteaseLyricsClient MakeClient(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var inner = new FakeHttpMessageHandler(handler);
        var http = new HttpClient(inner) { BaseAddress = new Uri(PlayerApiClient.DefaultBaseAddress) };
        return new NeteaseLyricsClient(http);
    }

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_handler(request));
    }
}
