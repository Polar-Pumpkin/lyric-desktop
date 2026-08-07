using System.Net;
using LyricOverlay.Core.Lyrics;
using static LyricOverlay.Core.Tests.HttpTestHelpers;

namespace LyricOverlay.Core.Tests;

public sealed class LrclibLyricsClientTests
{
    [Fact]
    public async Task GetLyricsAsync_ExactGetHit_ReturnsFound()
    {
        var client = MakeClient(request =>
        {
            Assert.StartsWith("/api/get", request.RequestUri!.PathAndQuery);
            return JsonResponse("""
                {
                  "id": 1,
                  "trackName": "海阔天空",
                  "artistName": "Beyond",
                  "syncedLyrics": "[00:10.00]海阔天空"
                }
                """);
        });

        var result = await client.GetLyricsAsync(Track("Beyond", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:10.00]海阔天空", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_GetMissesThenSearchHits_ReturnsSearchCandidate()
    {
        var client = MakeClient(request =>
        {
            if (request.RequestUri!.PathAndQuery.StartsWith("/api/get"))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            Assert.StartsWith("/api/search", request.RequestUri.PathAndQuery);
            return JsonResponse("""
                [
                  { "id": 1, "trackName": "海阔天空", "artistName": "Beyond", "syncedLyrics": "[00:10.00]天空" },
                  { "id": 2, "trackName": "其它歌", "artistName": "Someone", "syncedLyrics": "[00:10.00]x" }
                ]
                """);
        });

        var result = await client.GetLyricsAsync(Track("Beyond", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:10.00]天空", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_GetReturnsMismatchedTrack_IsRejectedAndSearchUsed()
    {
        var client = MakeClient(request =>
        {
            if (request.RequestUri!.PathAndQuery.StartsWith("/api/get"))
            {
                return JsonResponse("""
                    { "id": 1, "trackName": "完全不同的歌", "artistName": "Someone", "syncedLyrics": "[00:10.00]x" }
                    """);
            }

            return JsonResponse("""
                [
                  { "id": 2, "trackName": "海阔天空", "artistName": "Beyond", "syncedLyrics": "[00:10.00]天空" }
                ]
                """);
        });

        var result = await client.GetLyricsAsync(Track("Beyond", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:10.00]天空", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_SearchCandidatesAllMismatched_ReturnsNoLyrics()
    {
        var client = MakeClient(request =>
            request.RequestUri!.PathAndQuery.StartsWith("/api/get")
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : JsonResponse("""
                    [
                      { "id": 1, "trackName": "海阔天空", "artistName": "Adele", "syncedLyrics": "[00:10.00]x" },
                      { "id": 2, "trackName": "Hello", "artistName": "Beyond", "syncedLyrics": "[00:10.00]y" }
                    ]
                    """));
        var result = await client.GetLyricsAsync(Track("Beyond", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_SyncedLyricsMissing_SkipsCandidate()
    {
        var client = MakeClient(_ => JsonResponse("""
            [
              { "id": 1, "trackName": "海阔天空", "artistName": "Beyond", "plainLyrics": "only plain" }
            ]
            """));

        var result = await client.GetLyricsAsync(Track("Beyond", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_NormalizedFuzzyMatch_AcceptsBracketsAndCaseDifferences()
    {
        var client = MakeClient(request =>
            request.RequestUri!.PathAndQuery.StartsWith("/api/get")
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : JsonResponse("""
                    [
                      { "id": 1, "trackName": "海阔天空 (Live)", "artistName": "beyond", "syncedLyrics": "[00:10.00]x" }
                    ]
                    """));

        var result = await client.GetLyricsAsync(Track("BEYOND", "海阔天空【现场版】"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ArtistEmptyRequested_MatchesByTitleOnly()
    {
        var client = MakeClient(_ => JsonResponse("""
            [
              { "id": 1, "trackName": "海阔天空", "artistName": "Beyond", "syncedLyrics": "[00:10.00]x" }
            ]
            """));

        var result = await client.GetLyricsAsync(Track("", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_RequestPath_UrlEncodesParameters()
    {
        var client = MakeClient(request =>
        {
            var query = request.RequestUri!.Query;
            Assert.Contains("artist_name=", query);
            Assert.Contains("track_name=", query);
            Assert.Contains(Uri.EscapeDataString("海阔 天空"), query);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await client.GetLyricsAsync(Track("Beyond & Co", "海阔 天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ExactGetFuzzyOnlyCandidate_IsRejectedAndSearchUsed()
    {
        var client = MakeClient(request =>
        {
            if (request.RequestUri!.PathAndQuery.StartsWith("/api/get"))
            {
                return JsonResponse("""
                    { "id": 1, "trackName": "海阔天空变奏曲", "artistName": "Beyond", "syncedLyrics": "[00:10.00]wrong" }
                    """);
            }

            return JsonResponse("""
                [
                  { "id": 2, "trackName": "海阔天空", "artistName": "Beyond", "syncedLyrics": "[00:10.00]right" }
                ]
                """);
        });

        var result = await client.GetLyricsAsync(Track("Beyond", "海阔天空"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:10.00]right", result.LrcText);
    }

    [Fact]
    public async Task GetLyricsAsync_SearchContainmentLongEnough_IsAccepted()
    {
        var client = MakeClient(request =>
            request.RequestUri!.PathAndQuery.StartsWith("/api/get")
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : JsonResponse("""
                    [
                      { "id": 1, "trackName": "California", "artistName": "Eagles", "syncedLyrics": "[00:10.00]x" }
                    ]
                    """));

        var result = await client.GetLyricsAsync(Track("Eagles", "Hotel California"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_SearchShortFragmentContainment_IsRejected()
    {
        var client = MakeClient(request =>
            request.RequestUri!.PathAndQuery.StartsWith("/api/get")
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : JsonResponse("""
                    [
                      { "id": 1, "trackName": "爱情", "artistName": "Beyond", "syncedLyrics": "[00:10.00]x" }
                    ]
                    """));

        var result = await client.GetLyricsAsync(Track("Beyond", "爱"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ExactFailedThenSearchNotFound_ReturnsFailed()
    {
        var client = MakeClient(request =>
            request.RequestUri!.PathAndQuery.StartsWith("/api/get")
                ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await client.GetLyricsAsync(Track("a", "b"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_404NotFound_ReturnsNoLyrics()
    {
        var client = MakeClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await client.GetLyricsAsync(Track("a", "b"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.NoLyrics, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_NonSuccessStatus_ReturnsFailed()
    {
        var client = MakeClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var result = await client.GetLyricsAsync(Track("a", "b"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_MalformedJson_ReturnsFailed()
    {
        var client = MakeClient(_ => JsonResponse("{ not json"));

        var result = await client.GetLyricsAsync(Track("a", "b"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ConnectionFailure_ReturnsFailed()
    {
        var client = MakeClient(_ => throw new HttpRequestException("connection refused"));

        var result = await client.GetLyricsAsync(Track("a", "b"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Failed, result.Status);
    }

    [Fact]
    public async Task GetLyricsAsync_ExternalCancellation_Propagates()
    {
        var client = MakeClient(_ => throw new HttpRequestException("unreachable"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await client.GetLyricsAsync(Track("a", "b"), cts.Token));
    }

    private static LyricsTrack Track(string artist, string title) => new("id", title, artist);

    private static LrclibLyricsClient MakeClient(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var inner = new FakeHttpMessageHandler(handler);
        var http = new HttpClient(inner) { BaseAddress = new Uri(LrclibLyricsClient.DefaultBaseAddress) };
        return new LrclibLyricsClient(http);
    }
}
