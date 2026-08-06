namespace LyricOverlay.Core.Lyrics;

/// <summary>Parsed lyrics for one track, ready for display.</summary>
public sealed class LyricsDocument
{
    /// <summary>Source the lyrics came from (e.g. "netease").</summary>
    public required string Source { get; init; }

    /// <summary>Timed lines in ascending time order.</summary>
    public IReadOnlyList<LyricLine> Lines { get; init; } = Array.Empty<LyricLine>();
}

/// <summary>Result of resolving lyrics for one track.</summary>
/// <param name="Failed">True when the sources could not be reached; the track should retry later.</param>
/// <param name="FromCache">True when the result came from the local cache.</param>
/// <param name="Document">Parsed lyrics, or null when the track has no lyrics (cached, not failed).</param>
public sealed record LyricsResolution(bool Failed, bool FromCache, LyricsDocument? Document);

/// <summary>
/// Resolves lyrics for a track: local cache first, then the Netease exact-match source.
/// Successful results (including "no lyrics") are cached so a track is never requested twice
/// within the cache TTL; transient source failures are reported as <see cref="LyricsResolution.Failed"/>
/// and are not cached.
/// </summary>
public sealed class LyricsResolver
{
    private readonly LyricCache _cache;
    private readonly NeteaseLyricsClient _netease;

    public LyricsResolver(LyricCache cache, NeteaseLyricsClient netease)
    {
        _cache = cache;
        _netease = netease;
    }

    public async Task<LyricsResolution> ResolveAsync(string trackId, DateTime utcNow, CancellationToken cancellationToken)
    {
        var cached = _cache.TryGet(trackId, utcNow);
        if (cached is not null)
        {
            return new LyricsResolution(false, true, BuildDocument(cached.Source, cached.LrcText, cached.TranslationText));
        }

        var fetched = await _netease.GetLyricsAsync(trackId, cancellationToken);
        if (fetched is null)
        {
            return new LyricsResolution(true, false, null);
        }

        var entry = new CachedLyric
        {
            TrackId = trackId,
            Source = "netease",
            LrcText = fetched.LrcText,
            TranslationText = fetched.TranslationText,
            FetchedAtUtc = utcNow,
        };
        _cache.Save(entry);
        return new LyricsResolution(false, false, BuildDocument(entry.Source, entry.LrcText, entry.TranslationText));
    }

    private static LyricsDocument? BuildDocument(string source, string lrcText, string translationText)
    {
        var lines = LrcParser.Parse(lrcText, translationText);
        if (lines.Count == 0)
        {
            return null;
        }

        return new LyricsDocument { Source = source, Lines = lines };
    }
}
