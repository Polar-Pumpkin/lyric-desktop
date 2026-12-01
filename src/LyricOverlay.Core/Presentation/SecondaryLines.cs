using LyricOverlay.Core.Config;
using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.Core.Presentation;

/// <summary>The dimmed lines shown under a lyric line, by <see cref="SecondaryLineMode"/>.</summary>
public static class SecondaryLines
{
    /// <summary>Font size of secondary lines relative to the main line (v2 value).</summary>
    public const double FontScale = 0.55;

    /// <summary>Opacity of secondary lines under the current line (v2 value).</summary>
    public const double Opacity = 0.75;

    /// <summary>Romanization first (it reads with the original), then translation; missing texts are skipped.</summary>
    public static IReadOnlyList<string> For(LyricLine? line, SecondaryLineMode mode)
    {
        if (line is null || mode == SecondaryLineMode.None)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>(2);
        if (mode is SecondaryLineMode.Romanization or SecondaryLineMode.TranslationAndRomanization
            && !string.IsNullOrWhiteSpace(line.Romanization))
        {
            result.Add(line.Romanization);
        }

        if (mode is SecondaryLineMode.Translation or SecondaryLineMode.TranslationAndRomanization
            && !string.IsNullOrWhiteSpace(line.Translation))
        {
            result.Add(line.Translation);
        }

        return result;
    }
}
