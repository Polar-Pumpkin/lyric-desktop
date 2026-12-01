using System.Collections.Concurrent;

namespace LyricOverlay.Core.Playback;

/// <summary>
/// In-memory cache of remote image bytes keyed by URL (album covers). Concurrent
/// requests for the same URL share a single download; caller cancellation only stops
/// the caller from waiting — the shared download still completes and is cached on
/// success. Completed-null (failed) entries are dropped on the next read, so a later
/// attempt retries. Successful results are kept for the process lifetime.
/// </summary>
public sealed class CoverImageCache
{
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, Task<byte[]?>> _downloads = new();

    public CoverImageCache(HttpClient http) => _http = http;

    /// <summary>Returns the image bytes for <paramref name="url"/>, or null on any failure.</summary>
    public Task<byte[]?> GetBytesAsync(string url, CancellationToken cancellationToken)
    {
        if (_downloads.TryGetValue(url, out var failed)
            && failed.IsCompletedSuccessfully
            && failed.Result is null)
        {
            // The cached attempt failed: drop it so a fresh download starts below.
            _downloads.TryRemove(new KeyValuePair<string, Task<byte[]?>>(url, failed));
        }

        var task = _downloads.GetOrAdd(url, DownloadAsync);
        return task.WaitAsync(cancellationToken);
    }

    private async Task<byte[]?> DownloadAsync(string url)
    {
        using var cts = new CancellationTokenSource(DownloadTimeout);
        try
        {
            using var response = await _http.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token);
            return bytes.Length > 0 ? bytes : null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            // Any failure (including the timeout) yields null; the next read drops the
            // entry so a later call retries.
            return null;
        }
    }
}
