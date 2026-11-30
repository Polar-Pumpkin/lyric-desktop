namespace LyricOverlay.Core.Lyrics;

/// <summary>Identity of the track lyrics are being resolved for.</summary>
/// <param name="TrackId">Track id within the player/source.</param>
/// <param name="Title">Track title, used for LRCLIB search.</param>
/// <param name="Artist">Artist name(s) joined with " / ", used for LRCLIB search.</param>
/// <param name="Source">
/// Provider the id belongs to (e.g. <c>netease</c>, <c>local</c>) when the player reports one.
/// Null for the legacy YesPlayMusic API. Ids are only unique within a source, so it also
/// prefixes the cache key.
/// </param>
public sealed record LyricsTrack(string TrackId, string Title, string Artist, string? Source = null)
{
    /// <summary>Cache/manual-lyrics key; identical to <see cref="TrackId"/> on the legacy path.</summary>
    public string CacheKey => Source is null ? TrackId : $"{Source}:{TrackId}";
}

/// <summary>Parsed lyrics for one track, ready for display.</summary>
public sealed class LyricsDocument
{
    /// <summary>Timed lines in ascending time order.</summary>
    public IReadOnlyList<LyricLine> Lines { get; init; } = Array.Empty<LyricLine>();
}

/// <summary>Result of resolving lyrics for one track.</summary>
/// <param name="Failed">True when the sources could not be reached; the track should retry later.</param>
/// <param name="FromCache">True when the result came from the local cache.</param>
/// <param name="Document">Parsed lyrics, or null when the track has no lyrics (cached, not failed).</param>
public sealed record LyricsResolution(bool Failed, bool FromCache, LyricsDocument? Document);

/// <summary>
/// Resolves lyrics for a track. Manual lyrics the user pasted for this track are an explicit
/// per-track override (per the issue: later plays of the track must hit the manual lyrics),
/// so they are consulted first even though the auto chain is "Netease exact → LRCLIB → manual".
/// Otherwise: local cache → Netease exact match → LRCLIB fallback. Successful results
/// (including "no lyrics") are cached so a track is never requested twice within the cache
/// TTL; transient source failures are reported as <see cref="LyricsResolution.Failed"/> and
/// are not cached. Manual lyrics are stored separately, never expire, and survive restarts.
/// </summary>
public sealed class LyricsResolver
{
    private readonly LyricCache _cache;
    private readonly ILyricsClient _netease;
    private readonly ILyricsClient _lrclib;
    private readonly ILyricsClient? _mcp;

    public LyricsResolver(LyricCache cache, ILyricsClient netease, ILyricsClient lrclib, ILyricsClient? mcp = null)
    {
        _cache = cache;
        _netease = netease;
        _lrclib = lrclib;
        _mcp = mcp;
    }

    public async Task<LyricsResolution> ResolveAsync(LyricsTrack track, DateTime utcNow, CancellationToken cancellationToken)
    {
        var cacheKey = track.CacheKey;
        var manual = _cache.TryGetManual(cacheKey);
        if (manual is not null)
        {
            return new LyricsResolution(false, true, BuildDocument(manual.LrcText, manual.TranslationText));
        }

        var cached = _cache.TryGet(cacheKey, utcNow);
        if (cached is not null)
        {
            return new LyricsResolution(false, true, BuildDocument(cached.LrcText, cached.TranslationText));
        }

        var failed = false;

        // YesPlayMusic 3.0 exposes lyrics through MCP, and the legacy /api/lyric reverse proxy
        // is gone there, so the two exact-id sources are mutually exclusive: MCP tracks never
        // consult the Netease client, and legacy tracks never consult MCP.
        if (_mcp is not null)
        {
            var mcp = await _mcp.GetLyricsAsync(track, cancellationToken);
            if (mcp.Status == LyricsFetchStatus.Found)
            {
                return CacheAndReturn(cacheKey, "mcp", mcp.LrcText, mcp.TranslationText, utcNow);
            }

            failed |= mcp.Status == LyricsFetchStatus.Failed;
        }

        if (track.Source is null)
        {
            var netease = await _netease.GetLyricsAsync(track, cancellationToken);
            if (netease.Status == LyricsFetchStatus.Found)
            {
                return CacheAndReturn(cacheKey, "netease", netease.LrcText, netease.TranslationText, utcNow);
            }

            failed |= netease.Status == LyricsFetchStatus.Failed;
        }

        var lrclib = await _lrclib.GetLyricsAsync(track, cancellationToken);
        if (lrclib.Status == LyricsFetchStatus.Found)
        {
            return CacheAndReturn(cacheKey, "lrclib", lrclib.LrcText, "", utcNow);
        }

        if (failed || lrclib.Status == LyricsFetchStatus.Failed)
        {
            return new LyricsResolution(true, false, null);
        }

        // Record which chain produced the (empty) result; MCP tracks never consult Netease.
        return CacheAndReturn(cacheKey, track.Source is null ? "netease" : "mcp", "", "", utcNow);
    }

    /// <summary>
    /// Saves user-pasted lyrics for a track and returns the parsed document. Returns null
    /// (without saving) when the text contains no timed lines.
    /// </summary>
    public LyricsDocument? ApplyManualLyrics(string trackId, string lrcText, DateTime utcNow)
    {
        var entry = new CachedLyric
        {
            TrackId = trackId,
            Source = "manual",
            LrcText = lrcText,
            FetchedAtUtc = utcNow,
        };
        var document = BuildDocument(entry.LrcText, entry.TranslationText);
        if (document is null)
        {
            return null;
        }

        _cache.SaveManual(entry);
        return document;
    }

    private LyricsResolution CacheAndReturn(
        string cacheKey, string source, string lrcText, string translationText, DateTime utcNow)
    {
        var entry = new CachedLyric
        {
            TrackId = cacheKey,
            Source = source,
            LrcText = lrcText,
            TranslationText = translationText,
            FetchedAtUtc = utcNow,
        };
        _cache.Save(entry);
        return new LyricsResolution(false, false, BuildDocument(entry.LrcText, entry.TranslationText));
    }

    private static LyricsDocument? BuildDocument(string lrcText, string translationText)
    {
        var lines = LrcParser.Parse(lrcText, translationText);
        if (lines.Count == 0)
        {
            return null;
        }

        return new LyricsDocument { Lines = lines };
    }
}
