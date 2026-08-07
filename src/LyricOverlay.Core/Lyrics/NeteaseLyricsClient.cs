using System.Text.Json;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Lyrics;

/// <summary>
/// Fetches lyrics by Netease track id through the YesPlayMusic local API reverse proxy
/// (<c>GET /api/lyric?id=&lt;trackId&gt;</c>, relative to the shared HttpClient's base
/// address). A failed or ambiguous response yields <see cref="LyricsFetchStatus.Failed"/>
/// (transient); a track that explicitly has no lyrics (<c>nolyric</c>/<c>uncollected</c>/
/// empty lrc) yields <see cref="LyricsFetchStatus.NoLyrics"/>.
/// </summary>
public sealed class NeteaseLyricsClient : ILyricsClient
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http;

    public NeteaseLyricsClient(HttpClient http) => _http = http;

    public async Task<LyricsFetchResult> GetLyricsAsync(LyricsTrack track, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.GetAsync($"/api/lyric?id={track.TrackId}", cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return LyricsFetchResult.Failed;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            return Parse(json);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return LyricsFetchResult.Failed;
        }
        catch (HttpRequestException)
        {
            return LyricsFetchResult.Failed;
        }
        catch (JsonException)
        {
            return LyricsFetchResult.Failed;
        }
    }

    private static LyricsFetchResult Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return LyricsFetchResult.Failed;
        }

        if (TryGetInt(root, "code", out var code) && code != 200)
        {
            return LyricsFetchResult.Failed;
        }

        if (JsonHelpers.GetBool(root, "nolyric") || JsonHelpers.GetBool(root, "uncollected"))
        {
            return LyricsFetchResult.NoLyrics;
        }

        if (!root.TryGetProperty("lrc", out var lrc) || lrc.ValueKind != JsonValueKind.Object)
        {
            return LyricsFetchResult.Failed;
        }

        var lrcText = JsonHelpers.GetString(lrc, "lyric");
        if (lrcText is null)
        {
            return LyricsFetchResult.Failed;
        }

        if (lrcText.Length == 0)
        {
            return LyricsFetchResult.NoLyrics;
        }

        var translationText = root.TryGetProperty("tlyric", out var tlyric)
            && tlyric.ValueKind == JsonValueKind.Object
            ? JsonHelpers.GetString(tlyric, "lyric") ?? ""
            : "";
        return LyricsFetchResult.Found(lrcText, translationText);
    }

    private static bool TryGetInt(JsonElement parent, string propertyName, out int value)
        => JsonHelpers.TryGetInt(parent, propertyName, out value);
}
