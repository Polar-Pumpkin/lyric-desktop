using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LyricOverlay.Core.Lyrics;

/// <summary>Outcome of an LRCLIB lookup.</summary>
/// <param name="LrcText">Synced LRC text when found; empty otherwise.</param>
/// <param name="Failed">True when the source could not be reached (transient; retry later),
/// as opposed to an authoritative "no synced lyrics" (null result).</param>
public sealed record LrclibLyricsResult(string LrcText, bool Failed);

/// <summary>
/// Fetches synced lyrics from LRCLIB (<c>https://lrclib.net/api</c>) for a track identified
/// by artist and title. The exact <c>/get</c> endpoint is tried first and only accepted when
/// the result equals the requested track after normalization; a <c>/search</c> fallback then
/// picks the first candidate that matches fuzzily. Candidates that are clearly not the
/// requested track are rejected, and lyrics without synced (timed) content are unusable.
/// "No lyrics" is reported as null; a reachable-but-failing source is reported via
/// <see cref="LrclibLyricsResult.Failed"/>.
/// </summary>
public sealed class LrclibLyricsClient
{
    public const string DefaultBaseAddress = "https://lrclib.net/api";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private static readonly Regex BracketContentPattern = new(
        @"\[[^\]]*\]|\([^)]*\)|【[^】]*】",
        RegexOptions.Compiled);

    private readonly HttpClient _http;

    public LrclibLyricsClient(HttpClient http)
    {
        _http = http;
        if (_http.Timeout == Timeout.InfiniteTimeSpan)
        {
            _http.Timeout = TimeSpan.FromSeconds(10);
        }
    }

    public async Task<LrclibLyricsResult?> GetLyricsAsync(
        string artistName, string trackName, CancellationToken cancellationToken)
    {
        var exact = await FetchAsync("/get", artistName, trackName, exactOnly: true, cancellationToken);
        if (exact is { Failed: false })
        {
            return exact;
        }

        var search = await FetchAsync("/search", artistName, trackName, exactOnly: false, cancellationToken);
        if (search is { Failed: false })
        {
            return search;
        }

        return exact is null && search is null ? null : new LrclibLyricsResult("", true);
    }

    private async Task<LrclibLyricsResult?> FetchAsync(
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
                return response.StatusCode == HttpStatusCode.NotFound ? null : new LrclibLyricsResult("", true);
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            using var document = JsonDocument.Parse(json);
            var match = FindMatch(document.RootElement, artistName, trackName, exactOnly);
            if (match is null)
            {
                return null;
            }

            var syncedLyrics = GetString(match.Value, "syncedLyrics");
            return string.IsNullOrEmpty(syncedLyrics) ? null : new LrclibLyricsResult(syncedLyrics, false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new LrclibLyricsResult("", true);
        }
        catch (HttpRequestException)
        {
            return new LrclibLyricsResult("", true);
        }
        catch (JsonException)
        {
            return new LrclibLyricsResult("", true);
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
        var candidateTrack = GetString(element, "trackName");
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

        var candidateArtist = GetString(element, "artistName");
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

    private static string? GetString(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;
}
