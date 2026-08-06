using System.Net;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Tests;

public sealed class LyricsResolverTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 8, 6, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-overlay-tests", Guid.NewGuid().ToString("N"));

    private int _requestCount;
    private Func<HttpRequestMessage, HttpResponseMessage> _neteaseHandler = _ => JsonResponse("""{}""");
    private Func<HttpRequestMessage, HttpResponseMessage> _lrclibHandler = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

    public LyricsResolverTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static LyricsTrack Track(string trackId) => new(trackId, "海阔天空", "Beyond");

    [Fact]
    public async Task ResolveAsync_Miss_FetchesFromNeteaseAndReturnsParsedDocument()
    {
        _neteaseHandler = _ => JsonResponse("""
            { "lrc": { "lyric": "[00:10.00]海阔天空" }, "tlyric": { "lyric": "[00:10.00]Boundless" } }
            """);
        var resolver = MakeResolver();

        var resolution = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.False(resolution.Failed);
        Assert.False(resolution.FromCache);
        Assert.NotNull(resolution.Document);
        var line = Assert.Single(resolution.Document.Lines);
        Assert.Equal("海阔天空", line.Text);
        Assert.Equal("Boundless", line.Translation);
        Assert.Equal("netease", resolution.Document.Source);
        Assert.Equal(1, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_SameTrackAgain_ServesFromCacheWithoutRequest()
    {
        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        var resolver = MakeResolver();
        await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        var resolution = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.NotNull(resolution.Document);
        Assert.True(resolution.FromCache);
        Assert.Equal(1, _requestCount);
        Assert.Equal("a", Assert.Single(resolution.Document.Lines).Text);
    }

    [Fact]
    public async Task ResolveAsync_NeteaseNoLyrics_LrclibNotFound_CachesEmptyResult_NoRepeatedRequests()
    {
        _neteaseHandler = _ => JsonResponse("""{ "nolyric": true }""");
        var resolver = MakeResolver();
        var first = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.Null(first.Document);
        Assert.False(first.Failed);
        Assert.Equal(3, _requestCount);

        var second = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.Null(second.Document);
        Assert.False(second.Failed);
        Assert.True(second.FromCache);
        Assert.Equal(3, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_NeteaseNoLyrics_LrclibFailure_ReturnsFailed_AndIsNotCached()
    {
        _neteaseHandler = _ => JsonResponse("""{ "nolyric": true }""");
        _lrclibHandler = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var resolver = MakeResolver();

        var first = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);
        var second = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.True(first.Failed);
        Assert.True(second.Failed);
        Assert.Equal(6, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_NeteaseNoLyrics_FallsBackToLrclibExactHit()
    {
        _neteaseHandler = _ => JsonResponse("""{ "nolyric": true }""");
        _lrclibHandler = _ => JsonResponse("""
            { "trackName": "海阔天空", "artistName": "Beyond", "syncedLyrics": "[00:10.00]海阔天空" }
            """);
        var resolver = MakeResolver();

        var resolution = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.False(resolution.Failed);
        Assert.False(resolution.FromCache);
        Assert.NotNull(resolution.Document);
        Assert.Equal("lrclib", resolution.Document.Source);
        Assert.Equal("海阔天空", Assert.Single(resolution.Document.Lines).Text);
        Assert.Equal(2, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_NeteaseFailedButLrclibHit_ServesLrclibAndCaches()
    {
        _neteaseHandler = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        _lrclibHandler = _ => JsonResponse("""
            { "trackName": "海阔天空", "artistName": "Beyond", "syncedLyrics": "[00:10.00]海阔天空" }
            """);
        var resolver = MakeResolver();

        var resolution = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.False(resolution.Failed);
        Assert.Equal("lrclib", resolution.Document!.Source);

        var cached = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);
        Assert.True(cached.FromCache);
    }

    [Fact]
    public async Task ResolveAsync_NeteaseHit_DoesNotCallLrclib()
    {
        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        _lrclibHandler = _ => throw new InvalidOperationException("LRCLIB must not be contacted");
        var resolver = MakeResolver();

        await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.Equal(1, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_BothSourcesFail_ReturnsFailed_AndIsNotCached()
    {
        _neteaseHandler = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        _lrclibHandler = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var resolver = MakeResolver();

        var first = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);
        var second = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.True(first.Failed);
        Assert.True(second.Failed);
        Assert.Equal(6, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_AmbiguousNeteaseResponse_IsFailedAndNotCached()
    {
        _neteaseHandler = _ => JsonResponse("""{ "code": 200, "lrc": null }""");
        var resolver = MakeResolver();

        var first = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);
        var second = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.True(first.Failed);
        Assert.True(second.Failed);
        Assert.Equal(6, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_ExpiredCache_Refetches()
    {
        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        var resolver = MakeResolver();
        await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        var resolution = await resolver.ResolveAsync(Track("123"), Now.AddDays(31), CancellationToken.None);

        Assert.False(resolution.FromCache);
        Assert.NotNull(resolution.Document);
        Assert.Equal(2, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_CachedTranslation_RoundTrips()
    {
        _neteaseHandler = _ => JsonResponse("""
            { "lrc": { "lyric": "[00:10.00]a" }, "tlyric": { "lyric": "[00:10.00]A" } }
            """);
        var resolver = MakeResolver();
        await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        var resolution = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.Equal("A", Assert.Single(resolution.Document!.Lines).Translation);
    }

    [Fact]
    public async Task ResolveAsync_TrackWithInvalidFilenameChars_CachesAndServes()
    {
        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        var resolver = MakeResolver();
        var track = new LyricsTrack("a/b\\c", "t", "a");

        await resolver.ResolveAsync(track, Now, CancellationToken.None);
        var resolution = await resolver.ResolveAsync(track, Now.AddMinutes(1), CancellationToken.None);

        Assert.True(resolution.FromCache);
        Assert.NotNull(resolution.Document);
        Assert.Equal(1, _requestCount);
    }

    [Fact]
    public async Task ApplyManualLyrics_ThenResolve_ServesManualWithoutRequests()
    {
        _lrclibHandler = _ => throw new InvalidOperationException("no request expected");
        var resolver = MakeResolver();

        var document = resolver.ApplyManualLyrics("123", "[00:10.00]手动歌词", Now);
        Assert.NotNull(document);
        Assert.Equal("手动歌词", Assert.Single(document!.Lines).Text);

        var resolution = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.False(resolution.Failed);
        Assert.NotNull(resolution.Document);
        Assert.Equal("manual", resolution.Document.Source);
        Assert.Equal(0, _requestCount);
    }

    [Fact]
    public async Task ApplyManualLyrics_OverridesCachedAutoResult()
    {
        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]auto" } }""");
        var resolver = MakeResolver();
        var auto = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);
        Assert.Equal("auto", Assert.Single(auto.Document!.Lines).Text);

        resolver.ApplyManualLyrics("123", "[00:10.00]manual", Now);
        var resolution = await resolver.ResolveAsync(Track("123"), Now.AddMinutes(1), CancellationToken.None);

        Assert.True(resolution.FromCache);
        Assert.Equal("manual", Assert.Single(resolution.Document!.Lines).Text);
        Assert.Equal(1, _requestCount);
    }

    [Fact]
    public async Task ApplyManualLyrics_InvalidTextWithoutTimestamps_IsNotSaved()
    {
        var resolver = MakeResolver();

        var document = resolver.ApplyManualLyrics("123", "没有时间戳", Now);

        Assert.Null(document);

        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]auto" } }""");
        var resolution = await resolver.ResolveAsync(Track("123"), Now, CancellationToken.None);

        Assert.Equal("netease", resolution.Document!.Source);
    }

    [Fact]
    public async Task ApplyManualLyrics_IsPerTrack()
    {
        var resolver = MakeResolver();
        resolver.ApplyManualLyrics("A", "[00:10.00]a", Now);

        _neteaseHandler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]b" } }""");
        var resolution = await resolver.ResolveAsync(Track("B"), Now, CancellationToken.None);

        Assert.Equal("netease", resolution.Document!.Source);
    }

    [Fact]
    public async Task ManualLyrics_SurviveResolverRecreation()
    {
        var cache = new LyricCache(_dir, TimeSpan.FromDays(30));
        var http1 = new HttpClient(new FakeHttpMessageHandler(_ => throw new InvalidOperationException("no request expected")));
        var firstResolver = new LyricsResolver(cache, new NeteaseLyricsClient(http1), new LrclibLyricsClient(http1));
        firstResolver.ApplyManualLyrics("123", "[00:10.00]persist", Now);

        var http2 = new HttpClient(new FakeHttpMessageHandler(_ => throw new InvalidOperationException("no request expected")));
        var secondResolver = new LyricsResolver(cache, new NeteaseLyricsClient(http2), new LrclibLyricsClient(http2));
        var resolution = await secondResolver.ResolveAsync(Track("123"), Now.AddDays(1), CancellationToken.None);

        Assert.False(resolution.Failed);
        Assert.Equal("manual", resolution.Document!.Source);
        Assert.Equal("persist", Assert.Single(resolution.Document.Lines).Text);
    }

    private LyricsResolver MakeResolver()
    {
        var inner = new FakeHttpMessageHandler(request =>
        {
            _requestCount++;
            return request.RequestUri!.Host == "127.0.0.1"
                ? _neteaseHandler(request)
                : _lrclibHandler(request);
        });
        var http = new HttpClient(inner) { BaseAddress = new Uri(PlayerApiClient.DefaultBaseAddress) };
        var cache = new LyricCache(_dir, TimeSpan.FromDays(30));
        return new LyricsResolver(cache, new NeteaseLyricsClient(http), new LrclibLyricsClient(http));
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
