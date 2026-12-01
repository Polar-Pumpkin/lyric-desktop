using System.Text.RegularExpressions;

namespace LyricOverlay.Core.Lyrics;

/// <summary>One timed lyric line, with an optional per-line translation.</summary>
/// <param name="TimeSeconds">Line start time in seconds, after any offset correction.</param>
/// <param name="Text">Main lyric text.</param>
/// <param name="Translation">Translation text, or null when none is available for this line.</param>
/// <param name="Romanization">Romanized text (e.g. romaji), or null when unavailable.</param>
/// <param name="Words">
/// Word-level timing for word-by-word karaoke. Reserved: no current source provides it,
/// so it is always null and renderers fall back to line-level progress.
/// </param>
public sealed record LyricLine(
    double TimeSeconds,
    string Text,
    string? Translation,
    string? Romanization = null,
    IReadOnlyList<LyricWord>? Words = null);

/// <summary>One timed word (or syllable) within a <see cref="LyricLine"/>.</summary>
/// <param name="StartSeconds">Absolute start time in seconds.</param>
/// <param name="DurationSeconds">How long the word takes to fill.</param>
/// <param name="Text">The word text, including any trailing space.</param>
public sealed record LyricWord(double StartSeconds, double DurationSeconds, string Text);

/// <summary>
/// Parses LRC lyrics text: <c>[mm:ss.xx]</c> timestamps (also <c>[mm:ss]</c>, milliseconds
/// precision, and hour-long durations), <c>[offset:+/-ms]</c> corrections, one line carrying
/// multiple timestamps (expanded into one line per timestamp), and optional translation text
/// merged onto primary lines by matching timestamps. Malformed input is tolerated: lines
/// without a parseable timestamp, blank lines, metadata tags and credit lines (作词/作曲/
/// 演唱 etc.) are dropped.
/// </summary>
public static class LrcParser
{
    /// <summary>
    /// Tolerance for matching a translation line to a primary line by time, in seconds.
    /// Timestamps of the original and translation documents can drift slightly, and the
    /// original may carry extra leading lines, so translations are matched to the nearest
    /// primary line within this window instead of by line order.
    /// </summary>
    private const double TranslationMatchTolerance = 0.5;

    private static readonly Regex TimestampPattern = new(
        @"\[(\d+):(\d{1,2})(?::(\d{1,2}))?(?:\.(\d{1,3}))?\]",
        RegexOptions.Compiled);

    private static readonly Regex OffsetTag = new(
        @"\[offset:([+-]?\d+)\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Lines that look like credit/attribution rather than lyrics (作词：xx etc.).</summary>
    private static readonly Regex CreditLinePattern = new(
        @"^(作词|作曲|编曲|制作人?|监制|演唱|原唱|翻唱|词曲|混音|录音|母带|和声|统筹|企划|出品|发行|版权|词|曲|OP|SP)[:：\s]",
        RegexOptions.Compiled);

    public static IReadOnlyList<LyricLine> Parse(
        string? lrcText, string? translationText = null, string? romanizationText = null)
    {
        var primary = ParseLines(lrcText);
        if (!string.IsNullOrEmpty(translationText))
        {
            MergeByTime(primary, ParseLines(translationText), (line, text) => line with { Translation = text });
        }

        if (!string.IsNullOrEmpty(romanizationText))
        {
            MergeByTime(primary, ParseLines(romanizationText), (line, text) => line with { Romanization = text });
        }

        return primary;
    }

    /// <summary>
    /// Merges secondary (translation/romanization) lines onto the primary lines they match by time, within
    /// <see cref="TranslationMatchTolerance"/>. Matching by timestamp (rather than line
    /// order) keeps translations aligned when the original document carries extra leading
    /// lines such as artist/composer credits, or when the two documents' timestamps drift.
    /// </summary>
    private static void MergeByTime(
        List<LyricLine> primary, List<LyricLine> secondary, Func<LyricLine, string, LyricLine> apply)
    {
        foreach (var translation in secondary)
        {
            var bestIndex = -1;
            var bestDistance = TranslationMatchTolerance;
            for (var i = 0; i < primary.Count; i++)
            {
                var distance = Math.Abs(primary[i].TimeSeconds - translation.TimeSeconds);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }

            if (bestIndex >= 0)
            {
                primary[bestIndex] = apply(primary[bestIndex], translation.Text);
            }
        }
    }

    private static List<LyricLine> ParseLines(string? text)
    {
        var lines = new List<LyricLine>();
        if (string.IsNullOrEmpty(text))
        {
            return lines;
        }

        var offsetSeconds = ParseOffset(text);
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var matches = TimestampPattern.Matches(line);
            if (matches.Count == 0)
            {
                continue;
            }

            var content = line;
            foreach (Match match in matches)
            {
                content = content.Replace(match.Value, "");
            }

            if (string.IsNullOrWhiteSpace(content) || CreditLinePattern.IsMatch(content.Trim()))
            {
                continue;
            }

            foreach (Match match in matches)
            {
                lines.Add(new LyricLine(Math.Max(0, TimestampSeconds(match) + offsetSeconds), content.Trim(), null));
            }
        }

        lines.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
        return lines;
    }

    private static double ParseOffset(string text)
    {
        var match = OffsetTag.Match(text);
        return match.Success && long.TryParse(match.Groups[1].Value, out var milliseconds)
            ? milliseconds / 1000.0
            : 0;
    }

    private static double TimestampSeconds(Match match)
    {
        var fraction = ParseFraction(match.Groups[4].Value);
        if (match.Groups[3].Success)
        {
            var hours = int.Parse(match.Groups[1].Value);
            var minutes = int.Parse(match.Groups[2].Value);
            var seconds = int.Parse(match.Groups[3].Value);
            return hours * 3600.0 + minutes * 60.0 + seconds + fraction;
        }

        var minuteValue = int.Parse(match.Groups[1].Value);
        var secondValue = int.Parse(match.Groups[2].Value);
        return minuteValue * 60.0 + secondValue + fraction;
    }

    private static double ParseFraction(string? value)
        => string.IsNullOrEmpty(value) ? 0 : double.Parse("0." + value.PadRight(3, '0'));
}
