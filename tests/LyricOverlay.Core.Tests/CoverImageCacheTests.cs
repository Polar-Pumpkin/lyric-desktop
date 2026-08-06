using System.Net;
using LyricOverlay.Core.Imaging;

namespace LyricOverlay.Core.Tests;

public sealed class CoverImageCacheTests
{
    [Fact]
    public async Task GetBytesAsync_ReturnsDownloadedBytes()
    {
        var cache = MakeCache(_ => ByteResponse([1, 2, 3]));

        var bytes = await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
    }

    [Fact]
    public async Task GetBytesAsync_SameUrlTwice_DownloadsOnlyOnce()
    {
        var requests = 0;
        var cache = MakeCache(_ =>
        {
            requests++;
            return ByteResponse([9, 9]);
        });

        await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);
        await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task GetBytesAsync_ConcurrentSameUrl_ShareSingleDownload()
    {
        var requests = 0;
        var cache = MakeCache(_ =>
        {
            requests++;
            return ByteResponse([7]);
        });

        var first = cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);
        var second = cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, requests);
        Assert.Equal(new byte[] { 7 }, results[0]);
        Assert.Equal(new byte[] { 7 }, results[1]);
    }

    [Fact]
    public async Task GetBytesAsync_HttpError_ReturnsNull()
    {
        var cache = MakeCache(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        Assert.Null(await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None));
    }

    [Fact]
    public async Task GetBytesAsync_ConnectionFailure_ReturnsNull()
    {
        var cache = MakeCache(_ => throw new HttpRequestException("connection refused"));

        Assert.Null(await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None));
    }

    [Fact]
    public async Task GetBytesAsync_EmptyBody_ReturnsNull()
    {
        var cache = MakeCache(_ => ByteResponse([]));

        Assert.Null(await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None));
    }

    [Fact]
    public async Task GetBytesAsync_FailedDownload_IsNotCached_AndRetriesOnNextCall()
    {
        var requests = 0;
        var cache = MakeCache(_ =>
        {
            requests++;
            return requests == 1
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : ByteResponse([5]);
        });

        Assert.Null(await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None));
        var bytes = await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        Assert.Equal(2, requests);
        Assert.Equal(new byte[] { 5 }, bytes);
    }

    [Fact]
    public async Task GetBytesAsync_SameUrlAfterSuccess_DoesNotRequestAgain()
    {
        var requests = 0;
        var cache = MakeCache(_ =>
        {
            requests++;
            return ByteResponse([3]);
        });

        await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);
        await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task GetBytesAsync_CanceledCall_StopsWaitingButResultIsStillCached()
    {
        var gated = new GatedHttpMessageHandler();
        var cache = new CoverImageCache(new HttpClient(gated) { BaseAddress = new Uri("http://127.0.0.1:27232") });

        using var cts = new CancellationTokenSource();
        cts.CancelAfter(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cache.GetBytesAsync("http://cdn/cover.jpg", cts.Token));

        gated.Gate.SetResult(ByteResponse([1, 2]));
        var bytes = await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        Assert.Equal(1, gated.Requests);
        Assert.Equal(new byte[] { 1, 2 }, bytes);
    }

    [Fact]
    public async Task GetBytesAsync_CanceledCall_WithFailedDownload_EventuallyRetries()
    {
        var gated = new GatedHttpMessageHandler();
        var cache = new CoverImageCache(new HttpClient(gated) { BaseAddress = new Uri("http://127.0.0.1:27232") });

        using var cts = new CancellationTokenSource();
        cts.CancelAfter(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cache.GetBytesAsync("http://cdn/cover.jpg", cts.Token));

        gated.Gate.SetResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        _ = await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        var retried = await cache.GetBytesAsync("http://cdn/cover.jpg", CancellationToken.None);

        Assert.Equal(2, gated.Requests);
        Assert.Equal(new byte[] { 9, 9 }, retried);
    }

    private static CoverImageCache MakeCache(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var http = new HttpClient(new FakeHttpMessageHandler(handler))
        {
            BaseAddress = new Uri("http://127.0.0.1:27232"),
        };
        return new CoverImageCache(http);
    }

    private static HttpResponseMessage ByteResponse(byte[] bytes)
        => new(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes),
        };

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_handler(request));
    }

    private sealed class GatedHttpMessageHandler : HttpMessageHandler
    {
        private int _requests;

        public TaskCompletionSource<HttpResponseMessage> Gate { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Requests => Volatile.Read(ref _requests);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _requests) == 1)
            {
                return await Gate.Task.WaitAsync(cancellationToken);
            }

            return ByteResponse([9, 9]);
        }
    }
}
