using LyricOverlay.Core.Config;
using T = LyricOverlay.Core.Config.Theme.TokenNames;

namespace LyricOverlay.Core.Theming;

/// <summary>Built-in read-only themes plus lookup over built-in and user themes.</summary>
public static class ThemeCatalog
{
    private const string UiFont = "Segoe UI Variable Display";
    private const string CjkFont = "Microsoft YaHei UI";

    /// <summary>清透: white text, light-blue accent. Every token is defined here; other themes fall back to it.</summary>
    public static readonly Theme Default = Make(Theme.DefaultId, "清透", new()
    {
        [T.Text] = "#FFFFFFFF",
        [T.TextSecondary] = "#CCFFFFFF",
        [T.Accent] = "#FF60CDFF",
        [T.KaraokeFill] = "#FF60CDFF",
        [T.KaraokeRemaining] = "#FFFFFFFF",
        [T.Shadow] = "#99000000",
        [T.Font] = UiFont,
        [T.ChineseFont] = CjkFont,
    });

    public static readonly IReadOnlyList<Theme> BuiltIn = new[]
    {
        Default,
        Make("neon", "霓虹", new()
        {
            [T.Text] = "#FFF5F0FF",
            [T.TextSecondary] = "#CCB8A8FF",
            [T.Accent] = "#FFFF4FD8",
            [T.KaraokeFill] = "#FF3CF0FF",
            [T.KaraokeRemaining] = "#FFF5F0FF",
            [T.Shadow] = "#CC2A0050",
            [T.Font] = UiFont,
            [T.ChineseFont] = CjkFont,
        }),
        Make("warm", "暖阳", new()
        {
            [T.Text] = "#FFFFF6E8",
            [T.TextSecondary] = "#CCFFE2B8",
            [T.Accent] = "#FFFFB347",
            [T.KaraokeFill] = "#FFFF8A3D",
            [T.KaraokeRemaining] = "#FFFFF6E8",
            [T.Shadow] = "#99401A00",
            [T.Font] = UiFont,
            [T.ChineseFont] = CjkFont,
        }),
        Make("ink", "墨白", new()
        {
            // Dark text for light wallpapers.
            [T.Text] = "#FF1C1C1C",
            [T.TextSecondary] = "#CC3A3A3A",
            [T.Accent] = "#FF005FB8",
            [T.KaraokeFill] = "#FF005FB8",
            [T.KaraokeRemaining] = "#FF1C1C1C",
            [T.Shadow] = "#66FFFFFF",
            [T.Font] = UiFont,
            [T.ChineseFont] = CjkFont,
        }),
    };

    public static bool IsBuiltIn(string? id)
        => BuiltIn.Any(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Built-in themes first, then user themes whose ids don't shadow a built-in.</summary>
    public static IReadOnlyList<Theme> All(IEnumerable<Theme>? userThemes)
        => BuiltIn.Concat((userThemes ?? Enumerable.Empty<Theme>()).Where(t => !IsBuiltIn(t.Id))).ToList();

    /// <summary>The theme with the id, or <see cref="Default"/>.</summary>
    public static Theme Find(string? id, IEnumerable<Theme>? userThemes)
        => All(userThemes).FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>Resolves the theme a layout uses against the config's user themes.</summary>
    public static ResolvedTheme Resolve(AppConfig config, LayoutScheme layout)
        => new(Find(layout.ThemeId, config.Themes));

    private static Theme Make(string id, string name, Dictionary<string, string> tokens)
        => new() { Id = id, Name = name, Tokens = new(tokens, StringComparer.OrdinalIgnoreCase) };
}
