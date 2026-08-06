using System.Text.RegularExpressions;

namespace LyricOverlay.Core.Lyrics;

/// <summary>One timed lyric line, with an optional per-line translation.</summary>
/// <param name="TimeSeconds">Line start time in seconds, after any offset correction.</param>
/// <param name="Text">Main lyric text.</param>
/// <param name="Translation">Translation text, or null when none is available for this line.</param>
public sealed record LyricLine(double TimeSeconds, string Text, string? Translation);

/// <summary>
/// Parses LRC lyrics text: <c>[mm:ss.xx]</c> timestamps (also <c>[mm:ss]</c>, milliseconds
/// precision, and hour-long durations), <c>[offset:+/-ms]</c> corrections, one line carrying
/// multiple timestamps (expanded into one line per timestamp), and optional translation text
/// merged onto primary lines by line order. Malformed input is tolerated: lines without a
/// parseable timestamp keep their text (no time), blank lines and metadata tags are dropped.
/// </summary>
public static class LrcParser
{
    private static readonly Regex TimestampPattern = new(
        @"\[(\d+):(\d{1,2})(?::(\d{1,2}))?(?:\.(\d{1,3}))?\]",
        RegexOptions.Compiled);

    private static readonly Regex OffsetTag = new(
        @"\[offset:([+-]?\d+)\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static IReadOnlyList<LyricLine> Parse(string? lrcText, string? translationText = null)
    {
        var primary = ParseLines(lrcText);
        var translations = ParseLines(translationText);

        for (var i = 0; i < primary.Count && i < translations.Count; i++)
        {
            primary[i] = primary[i] with { Translation = translations[i].Text };
        }

        return primary;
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

            if (string.IsNullOrWhiteSpace(content))
            {
                continue;
            }

            foreach (Match match in matches)
            {
                lines.Add(new LyricLine(Math.Max(0, TimestampSeconds(match) + offsetSeconds), content, null));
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
