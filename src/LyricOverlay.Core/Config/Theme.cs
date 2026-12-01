namespace LyricOverlay.Core.Config;

/// <summary>主题: named values for the <c>@token</c> references used by element colors and fonts.</summary>
public sealed class Theme
{
    public const string DefaultId = "default";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Token name (without <c>@</c>) to value: ARGB hex for colors, family name for fonts.</summary>
    public Dictionary<string, string> Tokens { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static class TokenNames
    {
        public const string Text = "text";
        public const string TextSecondary = "textSecondary";
        public const string Accent = "accent";
        public const string KaraokeFill = "karaokeFill";
        public const string KaraokeRemaining = "karaokeRemaining";
        public const string Shadow = "shadow";
        public const string Font = "font";
        public const string ChineseFont = "chineseFont";

        public static readonly IReadOnlyList<string> All = new[]
        {
            Text, TextSecondary, Accent, KaraokeFill, KaraokeRemaining, Shadow, Font, ChineseFont,
        };
    }

    public Theme Clone() => new()
    {
        Id = Id,
        Name = Name,
        Tokens = new Dictionary<string, string>(Tokens, StringComparer.OrdinalIgnoreCase),
    };
}
