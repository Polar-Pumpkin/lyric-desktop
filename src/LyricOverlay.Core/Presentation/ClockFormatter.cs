using System.Globalization;
using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Presentation;

public readonly record struct ClockText(string Time, string? Date);

public static class ClockFormatter
{
    public const string DefaultDateFormat = "yyyy-MM-dd ddd";

    public static string Pattern(ClockFormat format) => format switch
    {
        ClockFormat.H24Seconds => "HH:mm:ss",
        ClockFormat.H12 => "h:mm tt",
        _ => "HH:mm",
    };

    /// <summary>Formats local time; an invalid custom time/date pattern falls back to the 24h preset / default date.</summary>
    public static ClockText Format(
        DateTime now,
        ClockFormat format,
        string? customFormat,
        bool showDate,
        string? dateFormat,
        CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var time = format == ClockFormat.Custom
            ? TryFormat(now, customFormat, culture) ?? now.ToString(Pattern(ClockFormat.H24), culture)
            : now.ToString(Pattern(format), culture);

        string? date = null;
        if (showDate)
        {
            date = TryFormat(now, dateFormat, culture) ?? now.ToString(DefaultDateFormat, culture);
        }

        return new ClockText(time, date);
    }

    private static string? TryFormat(DateTime now, string? pattern, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return null;
        }

        try
        {
            var text = now.ToString(pattern, culture);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
