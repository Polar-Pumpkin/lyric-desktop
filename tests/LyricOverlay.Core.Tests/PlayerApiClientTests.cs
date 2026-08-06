using System.Net;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Tests;

public sealed class PlayerApiClientTests
{
    [Fact]
    public async Task GetPlayerAsync_ParsesTypicalResponse()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": {
                "id": 123456,
                "name": "海阔天空",
                "ar": [ { "id": 94779, "name": "Beyond" } ],
                "al": { "id": 1, "name": "乐与怒", "picUrl": "http://p1.music.126.net/cover.jpg" },
                "dt": 245400
              },
              "progress": 42.5
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal("123456", poll.TrackId);
        Assert.Equal("海阔天空", poll.Title);
        Assert.Equal(new[] { "Beyond" }, poll.Artists);
        Assert.Equal("乐与怒", poll.AlbumName);
        Assert.Equal("http://p1.music.126.net/cover.jpg", poll.PicUrl);
        Assert.Equal(42.5, poll.PositionRaw);
        Assert.Equal(245400, poll.DurationRaw);
    }

    [Fact]
    public async Task GetPlayerAsync_LegacyTrackKeys_AreUsedAsFallback()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": {
                "id": 1,
                "title": "老字段",
                "artists": ["Old Artist"],
                "album": { "name": "旧专辑", "picUrl": "http://old/cover.jpg" },
                "duration": 180000
              },
              "progress": 0
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal("老字段", poll.Title);
        Assert.Equal(new[] { "Old Artist" }, poll.Artists);
        Assert.Equal("旧专辑", poll.AlbumName);
        Assert.Equal("http://old/cover.jpg", poll.PicUrl);
        Assert.Equal(180000, poll.DurationRaw);
    }

    [Fact]
    public async Task GetPlayerAsync_ArtistsAsObjectsWithName_AreExtracted()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": {
                "id": 1,
                "title": "t",
                "artists": [ { "name": "A" }, { "name": "B" } ]
              },
              "progress": 0
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal(new[] { "A", "B" }, poll.Artists);
    }

    [Fact]
    public async Task GetPlayerAsync_ArtistStringFallback_IsUsedWhenArtistsListMissing()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": { "id": 1, "title": "t", "artist": "Solo Artist" },
              "progress": 0
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal(new[] { "Solo Artist" }, poll.Artists);
    }

    [Fact]
    public async Task GetPlayerAsync_StringProgress_ParsesWithInvariantCulture()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": { "id": 1, "title": "t" },
              "progress": "12.75"
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal(12.75, poll.PositionRaw);
    }

    [Fact]
    public async Task GetPlayerAsync_StringDuration_ParsesWithInvariantCulture()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": { "id": 1, "title": "t", "duration": "245400" },
              "progress": 0
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal(245400, poll.DurationRaw);
    }

    [Fact]
    public async Task GetPlayerAsync_TrackWithoutDuration_YieldsZeroDuration()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": { "id": 1, "title": "t" },
              "progress": 1
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Equal(0, poll.DurationRaw);
    }

    [Fact]
    public async Task GetPlayerAsync_TrackWithoutAlbum_YieldsNullAlbumFields()
    {
        var client = MakeClient(_ => JsonResponse("""
            {
              "currentTrack": { "id": 1, "title": "t" },
              "progress": 1
            }
            """));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Null(poll.AlbumName);
        Assert.Null(poll.PicUrl);
    }

    [Fact]
    public async Task GetPlayerAsync_MissingCurrentTrack_YieldsEmptyPoll()
    {
        var client = MakeClient(_ => JsonResponse("""{ "progress": 0 }"""));

        var poll = await client.GetPlayerAsync(CancellationToken.None);

        Assert.NotNull(poll);
        Assert.Null(poll.TrackId);
        Assert.Equal("", poll.Title);
    }

    [Fact]
    public async Task GetPlayerAsync_NonSuccessStatus_ReturnsNull()
    {
        var client = MakeClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        Assert.Null(await client.GetPlayerAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetPlayerAsync_ConnectionFailure_ReturnsNull()
    {
        var client = MakeClient(_ => throw new HttpRequestException("connection refused"));

        Assert.Null(await client.GetPlayerAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetPlayerAsync_MalformedJson_ReturnsNull()
    {
        var client = MakeClient(_ => JsonResponse("{ definitely not json"));

        Assert.Null(await client.GetPlayerAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetPlayerAsync_ExternalCancellation_Propagates()
    {
        var client = MakeClient(_ => throw new HttpRequestException("unreachable"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await client.GetPlayerAsync(cts.Token));
    }

    private static PlayerApiClient MakeClient(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var inner = new FakeHttpMessageHandler(handler);
        var http = new HttpClient(inner) { BaseAddress = new Uri(PlayerApiClient.DefaultBaseAddress) };
        return new PlayerApiClient(http);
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
