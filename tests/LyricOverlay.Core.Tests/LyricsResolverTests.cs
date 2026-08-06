using System.Net;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Tests;

public sealed class LyricsResolverTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 8, 6, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-overlay-tests", Guid.NewGuid().ToString("N"));

    private int _requestCount;
    private Func<HttpRequestMessage, HttpResponseMessage> _handler = _ => JsonResponse("""{}""");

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

    [Fact]
    public async Task ResolveAsync_Miss_FetchesFromNeteaseAndReturnsParsedDocument()
    {
        _handler = _ => JsonResponse("""
            { "lrc": { "lyric": "[00:10.00]海阔天空" }, "tlyric": { "lyric": "[00:10.00]Boundless" } }
            """);
        var resolver = MakeResolver();

        var resolution = await resolver.ResolveAsync("123", Now, CancellationToken.None);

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
        _handler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        var resolver = MakeResolver();
        await resolver.ResolveAsync("123", Now, CancellationToken.None);

        var resolution = await resolver.ResolveAsync("123", Now.AddMinutes(1), CancellationToken.None);

        Assert.NotNull(resolution.Document);
        Assert.True(resolution.FromCache);
        Assert.Equal(1, _requestCount);
        Assert.Equal("a", Assert.Single(resolution.Document.Lines).Text);
    }

    [Fact]
    public async Task ResolveAsync_NoLyricsTrack_CachesEmptyResult_NoRepeatedRequests()
    {
        _handler = _ => JsonResponse("""{ "nolyric": true }""");
        var resolver = MakeResolver();
        var first = await resolver.ResolveAsync("123", Now, CancellationToken.None);

        Assert.Null(first.Document);
        Assert.False(first.Failed);

        var second = await resolver.ResolveAsync("123", Now.AddMinutes(1), CancellationToken.None);

        Assert.Null(second.Document);
        Assert.False(second.Failed);
        Assert.True(second.FromCache);
        Assert.Equal(1, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_ClientFailure_ReturnsFailed_AndIsNotCached()
    {
        _handler = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var resolver = MakeResolver();

        var first = await resolver.ResolveAsync("123", Now, CancellationToken.None);
        var second = await resolver.ResolveAsync("123", Now.AddMinutes(1), CancellationToken.None);

        Assert.True(first.Failed);
        Assert.True(second.Failed);
        Assert.Equal(2, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_AmbiguousResponse_IsFailedAndNotCached()
    {
        _handler = _ => JsonResponse("""{ "code": 200, "lrc": null }""");
        var resolver = MakeResolver();

        var first = await resolver.ResolveAsync("123", Now, CancellationToken.None);
        var second = await resolver.ResolveAsync("123", Now.AddMinutes(1), CancellationToken.None);

        Assert.True(first.Failed);
        Assert.True(second.Failed);
        Assert.Equal(2, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_ExpiredCache_Refetches()
    {
        _handler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        var resolver = MakeResolver();
        await resolver.ResolveAsync("123", Now, CancellationToken.None);

        var resolution = await resolver.ResolveAsync("123", Now.AddDays(31), CancellationToken.None);

        Assert.False(resolution.FromCache);
        Assert.NotNull(resolution.Document);
        Assert.Equal(2, _requestCount);
    }

    [Fact]
    public async Task ResolveAsync_CachedTranslation_RoundTrips()
    {
        _handler = _ => JsonResponse("""
            { "lrc": { "lyric": "[00:10.00]a" }, "tlyric": { "lyric": "[00:10.00]A" } }
            """);
        var resolver = MakeResolver();
        await resolver.ResolveAsync("123", Now, CancellationToken.None);

        var resolution = await resolver.ResolveAsync("123", Now.AddMinutes(1), CancellationToken.None);

        Assert.Equal("A", Assert.Single(resolution.Document!.Lines).Translation);
    }

    [Fact]
    public async Task ResolveAsync_TrackWithInvalidFilenameChars_CachesAndServes()
    {
        _handler = _ => JsonResponse("""{ "lrc": { "lyric": "[00:10.00]a" } }""");
        var resolver = MakeResolver();

        await resolver.ResolveAsync("a/b\\c", Now, CancellationToken.None);
        var resolution = await resolver.ResolveAsync("a/b\\c", Now.AddMinutes(1), CancellationToken.None);

        Assert.True(resolution.FromCache);
        Assert.NotNull(resolution.Document);
        Assert.Equal(1, _requestCount);
    }

    private LyricsResolver MakeResolver()
    {
        var inner = new FakeHttpMessageHandler(request =>
        {
            _requestCount++;
            return _handler(request);
        });
        var http = new HttpClient(inner) { BaseAddress = new Uri(PlayerApiClient.DefaultBaseAddress) };
        var cache = new LyricCache(_dir, TimeSpan.FromDays(30));
        return new LyricsResolver(cache, new NeteaseLyricsClient(http));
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
