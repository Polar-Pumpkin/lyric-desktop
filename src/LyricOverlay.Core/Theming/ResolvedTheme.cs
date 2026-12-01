using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Theming;

/// <summary>
/// A theme ready for rendering. <see cref="Resolve"/> turns a parameter value into a literal:
/// <c>@token</c> values look up the theme, then <see cref="ThemeCatalog.Default"/>; any other
/// value is a literal and passes through unchanged.
/// </summary>
public sealed class ResolvedTheme
{
    public const char TokenPrefix = '@';

    public ResolvedTheme(Theme theme)
    {
        Theme = theme;
    }

    public Theme Theme { get; }

    public static bool IsToken(string? value)
        => value is { Length: > 1 } && value[0] == TokenPrefix;

    public static string Token(string name) => TokenPrefix + name;

    /// <summary>
    /// Literal value for <paramref name="value"/>. Unknown tokens resolve to
    /// <paramref name="fallback"/> (or the empty string), never to the token text itself.
    /// </summary>
    public string Resolve(string? value, string? fallback = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback ?? "";
        }

        if (!IsToken(value))
        {
            return value;
        }

        var name = value[1..];
        if (Theme.Tokens.TryGetValue(name, out var own) && !string.IsNullOrWhiteSpace(own) && !IsToken(own))
        {
            return own;
        }

        if (ThemeCatalog.Default.Tokens.TryGetValue(name, out var builtIn))
        {
            return builtIn;
        }

        return fallback ?? "";
    }
}
