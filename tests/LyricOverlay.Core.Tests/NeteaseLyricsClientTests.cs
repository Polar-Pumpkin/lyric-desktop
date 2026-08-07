using System.Net;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.YesPlayMusic;
using static LyricOverlay.Core.Tests.HttpTestHelpers;

namespace LyricOverlay.Core.Tests;

public sealed class NeteaseLyricsClientTests
{
    [Fact]
    public async Task GetLyricsAsync_TypicalResponse_ReturnsFoundWithLrcAndTranslation()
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

        var result = await client.GetLyricsAsync(Track("123456"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:10.00]海阔天空", result.LrcText);
        Assert.Equal("[00:10.00]Boundless oceans", result.TranslationText);
    }

    [Fact]
    public async Task GetLyricsAsync_NoLyricFlag_ReturnsNoLyrics()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "nolyric": true }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
        Assert.Equal("", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_UncollectedFlag_ReturnsNoLyrics()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "uncollected": true }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
        Assert.Equal("", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_EmptyLrcText_ReturnsNoLyrics()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": { "lyric": "" } }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_LrcMissing_ReturnsFailed()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "tlyric": { "lyric": "x" } }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_LrcNull_ReturnsFailed()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": null }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_LyricFieldNull_ReturnsFailed()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": { "lyric": null } }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_TlyricMissing_YieldsEmptyTranslation()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 200, "lrc": { "lyric": "[00:00.00]x" } }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:00.00]x", result.LrcText);
        Assert.Equal("", result.TranslationText);
    }

    [Fact]
    public async Task GetLyricsAsync_NonSuccessCode_ReturnsFailed()
    {
        var client = MakeClient(_ => JsonResponse("""{ "code": 404 }"""));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_NonSuccessStatus_ReturnsFailed()
    {
        var client = MakeClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_MalformedJson_ReturnsFailed()
    {
        var client = MakeClient(_ => JsonResponse("{ not json"));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ConnectionFailure_ReturnsFailed()
    {
        var client = MakeClient(_ => throw new HttpRequestException("connection refused"));

        var result = await client.GetLyricsAsync(Track("1"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ExternalCancellation_Propagates()
    {
        var client = MakeClient(_ => throw new HttpRequestException("unreachable"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await client.GetLyricsAsync(Track("1"), cts.Token));
    }

    private static LyricsTrack Track(string id) => new(id, "title", "artist");

    private static NeteaseLyricsClient MakeClient(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var inner = new FakeHttpMessageHandler(handler);
        var http = new HttpClient(inner) { BaseAddress = new Uri(PlayerApiClient.DefaultBaseAddress) };
        return new NeteaseLyricsClient(http);
    }
}
