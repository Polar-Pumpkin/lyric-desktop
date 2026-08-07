using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.Lyrics;

/// <summary>
/// Fetches synced lyrics from LRCLIB (<c>https://lrclib.net/api</c>) for a track identified
/// by artist and title. The exact <c>/get</c> endpoint is tried first and only accepted when
/// the result equals the requested track after normalization; a <c>/search</c> fallback then
/// picks the first candidate that matches fuzzily. Candidates that are clearly not the
/// requested track are rejected, and lyrics without synced (timed) content are unusable.
/// "No lyrics" is reported as <see cref="LyricsFetchStatus.NoLyrics"/>; a reachable-but-failing
/// source is reported as <see cref="LyricsFetchStatus.Failed"/>.
/// </summary>
public sealed class LrclibLyricsClient : ILyricsClient
{
    public const string DefaultBaseAddress = "https://lrclib.net/api";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private static readonly Regex BracketContentPattern = new(
        @"\[[^\]]*\]|\([^)]*\)|【[^】]*】",
        RegexOptions.Compiled);

    private readonly HttpClient _http;

    public LrclibLyricsClient(HttpClient http) => _http = http;

    public async Task<LyricsFetchResult> GetLyricsAsync(LyricsTrack track, CancellationToken cancellationToken)
    {
        var exact = await FetchAsync("/get", track.Artist, track.Title, exactOnly: true, cancellationToken);
        if (exact.Status == LyricsFetchStatus.Found)
        {
            return exact;
        }

        var search = await FetchAsync("/search", track.Artist, track.Title, exactOnly: false, cancellationToken);
        if (search.Status == LyricsFetchStatus.Found)
        {
            return search;
        }

        return exact.Status == LyricsFetchStatus.Failed || search.Status == LyricsFetchStatus.Failed
            ? LyricsFetchResult.Failed
            : LyricsFetchResult.NoLyrics;
    }

    private async Task<LyricsFetchResult> FetchAsync(
        string endpoint, string artistName, string trackName, bool exactOnly, CancellationToken cancellationToken)
    {
        // Absolute URL: LRCLIB is a foreign host, and the shared HttpClient's base address
        // belongs to the YesPlayMusic local API and must not be mutated.
        var url = DefaultBaseAddress
            + $"{endpoint}?artist_name={Uri.EscapeDataString(artistName)}&track_name={Uri.EscapeDataString(trackName)}";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return response.StatusCode == HttpStatusCode.NotFound
                    ? LyricsFetchResult.NoLyrics
                    : LyricsFetchResult.Failed;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            using var document = JsonDocument.Parse(json);
            var match = FindMatch(document.RootElement, artistName, trackName, exactOnly);
            if (match is null)
            {
                return LyricsFetchResult.NoLyrics;
            }

            var syncedLyrics = JsonHelpers.GetString(match.Value, "syncedLyrics");
            return string.IsNullOrEmpty(syncedLyrics)
                ? LyricsFetchResult.NoLyrics
                : LyricsFetchResult.Found(syncedLyrics);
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

    private static JsonElement? FindMatch(JsonElement root, string artistName, string trackName, bool exactOnly)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            return Matches(artistName, trackName, root, exactOnly) ? root : null;
        }

        if (root.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var element in root.EnumerateArray())
        {
            if (Matches(artistName, trackName, element, exactOnly))
            {
                return element;
            }
        }

        return null;
    }

    private static bool Matches(string requestedArtist, string requestedTrack, JsonElement element, bool exactOnly)
    {
        var candidateTrack = JsonHelpers.GetString(element, "trackName");
        if (string.IsNullOrEmpty(candidateTrack))
        {
            return false;
        }

        var trackMatches = exactOnly
            ? Normalize(requestedTrack) == Normalize(candidateTrack)
            : FuzzyMatch(Normalize(requestedTrack), Normalize(candidateTrack));
        if (!trackMatches)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(requestedArtist))
        {
            return true;
        }

        var candidateArtist = JsonHelpers.GetString(element, "artistName");
        if (string.IsNullOrEmpty(candidateArtist))
        {
            return false;
        }

        return exactOnly
            ? Normalize(requestedArtist) == Normalize(candidateArtist)
            : FuzzyMatch(Normalize(requestedArtist), Normalize(candidateArtist));
    }

    /// <summary>Equal after normalization, or containment when the contained side is long
    /// enough to trust (rejects fragments like a one-character title swallowing anything).</summary>
    private static bool FuzzyMatch(string a, string b)
    {
        if (a == b)
        {
            return true;
        }

        const int minContainedLength = 3;
        return a.Length >= minContainedLength && b.Contains(a, StringComparison.Ordinal)
            || b.Length >= minContainedLength && a.Contains(b, StringComparison.Ordinal);
    }

    /// <summary>Lowercase, bracket/parenthesis content stripped, all whitespace removed.</summary>
    private static string Normalize(string value)
        => string.Concat(BracketContentPattern.Replace(value.ToLowerInvariant(), "").Where(c => !char.IsWhiteSpace(c)));
}
