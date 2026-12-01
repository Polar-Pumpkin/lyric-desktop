namespace LyricOverlay.Core.Lyrics;

/// <summary>Outcome of a lyrics source lookup.</summary>
public enum LyricsFetchStatus
{
    /// <summary>Lyrics found and usable.</summary>
    Found,

    /// <summary>The source authoritatively reports no (synced) lyrics; the outcome is cacheable.</summary>
    NoLyrics,

    /// <summary>The source could not be reached or returned an unusable response; transient, retry later.</summary>
    Failed,

    /// <summary>This source does not apply to the track (e.g. the MCP lyric tool for a legacy track); not a failure.</summary>
    NotApplicable,
}

/// <summary>Result of a lyrics source lookup.</summary>
/// <param name="Status">Tri-state outcome; see <see cref="LyricsFetchStatus"/>.</param>
/// <param name="LrcText">Synced LRC text; non-empty only when <see cref="Status"/> is <see cref="LyricsFetchStatus.Found"/>.</param>
/// <param name="TranslationText">Translation LRC text; empty when unavailable.</param>
/// <param name="RomanizationText">Romanization (e.g. romaji) LRC text; empty when unavailable.</param>
public sealed record LyricsFetchResult(
    LyricsFetchStatus Status, string LrcText, string TranslationText, string RomanizationText = "")
{
    public static LyricsFetchResult Found(string lrcText, string translationText = "", string romanizationText = "")
        => new(LyricsFetchStatus.Found, lrcText, translationText, romanizationText);

    public static LyricsFetchResult NoLyrics => new(LyricsFetchStatus.NoLyrics, "", "");

    public static LyricsFetchResult Failed => new(LyricsFetchStatus.Failed, "", "");

    public static LyricsFetchResult NotApplicable => new(LyricsFetchStatus.NotApplicable, "", "");
}

/// <summary>
/// Contract for a lyrics source. Each implementation uses the identity fields of
/// <see cref="LyricsTrack"/> it knows: Netease by id, LRCLIB by artist and title.
/// Every implementation reports the same tri-state outcome, so callers never have to
/// guess intent from null-ness.
/// </summary>
public interface ILyricsClient
{
    Task<LyricsFetchResult> GetLyricsAsync(LyricsTrack track, CancellationToken cancellationToken);
}
