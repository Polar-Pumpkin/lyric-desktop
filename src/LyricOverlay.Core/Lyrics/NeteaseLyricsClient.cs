using System.Text.Json;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Lyrics;

/// <summary>Raw lyrics fetched from the Netease API (via the YesPlayMusic reverse proxy).</summary>
/// <param name="LrcText">Primary LRC text, empty when the track has no lyrics.</param>
/// <param name="TranslationText">Translation LRC text, empty when unavailable.</param>
public sealed record NeteaseLyricsResult(string LrcText, string TranslationText);

/// <summary>
/// Fetches lyrics by Netease track id through the YesPlayMusic local API reverse proxy
/// (<c>GET /api/lyric?id=&lt;trackId&gt;</c>). A failed or ambiguous response yields null
/// (not cached by the resolver); a track that explicitly has no lyrics
/// (<c>nolyric</c>/<c>uncollected</c>/empty lrc) yields an empty <see cref="NeteaseLyricsResult"/>.
/// </summary>
public sealed class NeteaseLyricsClient
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http;

    public NeteaseLyricsClient(HttpClient http)
    {
        _http = http;
        _http.BaseAddress ??= new Uri(PlayerApiClient.DefaultBaseAddress);
        if (_http.Timeout == Timeout.InfiniteTimeSpan)
        {
            _http.Timeout = TimeSpan.FromSeconds(10);
        }
    }

    public async Task<NeteaseLyricsResult?> GetLyricsAsync(string trackId, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.GetAsync($"/api/lyric?id={trackId}", cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            return Parse(json);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static NeteaseLyricsResult? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (TryGetInt(root, "code", out var code) && code != 200)
        {
            return null;
        }

        if (GetBool(root, "nolyric") || GetBool(root, "uncollected"))
        {
            return new NeteaseLyricsResult("", "");
        }

        if (!root.TryGetProperty("lrc", out var lrc) || lrc.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var lrcText = GetString(lrc, "lyric");
        if (lrcText is null)
        {
            return null;
        }

        var translationText = root.TryGetProperty("tlyric", out var tlyric)
            && tlyric.ValueKind == JsonValueKind.Object
            ? GetString(tlyric, "lyric") ?? ""
            : "";
        return new NeteaseLyricsResult(lrcText, translationText);
    }

    private static bool TryGetInt(JsonElement parent, string propertyName, out int value)
    {
        if (parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt32(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static bool GetBool(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.True;

    private static string? GetString(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;
}
