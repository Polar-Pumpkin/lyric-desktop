namespace LyricOverlay.Core.Config;

/// <summary>主题: named values for the <c>@token</c> references used by element colors and fonts.</summary>
public sealed class Theme
{
    public const string DefaultId = "default";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Token name (without <c>@</c>) to value: ARGB hex for colors, family name for fonts.</summary>
    public Dictionary<string, string> Tokens { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static readonly IReadOnlyList<string> TokenNames = new[]
    {
        "text", "textSecondary", "accent", "karaokeFill", "karaokeRemaining", "shadow", "font", "chineseFont",
    };

    public Theme Clone() => new()
    {
        Id = Id,
        Name = Name,
        Tokens = new Dictionary<string, string>(Tokens, StringComparer.OrdinalIgnoreCase),
    };
}
