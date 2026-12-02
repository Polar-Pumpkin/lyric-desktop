using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Theming;

/// <summary>
/// Edits to the user's themes. Built-in themes are read-only: to change one, <see cref="SaveAs"/> copies
/// it into a user theme first.
/// </summary>
public static class ThemeEditing
{
    public const string NewThemeName = "我的主题";

    /// <summary>Adds a copy of <paramref name="source"/> as a user theme with a fresh id; the source is untouched.</summary>
    public static Theme SaveAs(AppConfig config, Theme source, string? name = null)
    {
        var copy = source.Clone();
        copy.Id = UniqueId(config);
        copy.Name = UniqueName(config, string.IsNullOrWhiteSpace(name) ? $"{source.Name} 副本" : name.Trim());
        config.Themes.Add(copy);
        return copy;
    }

    /// <summary>Sets one token of a user theme. False for built-in or unknown themes and blank values.</summary>
    public static bool SetToken(AppConfig config, string themeId, string token, string value)
    {
        if (FindUser(config, themeId) is not { } theme || string.IsNullOrWhiteSpace(value)
            || !Theme.TokenNames.All.Contains(token, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        if (theme.Tokens.TryGetValue(token, out var current) && current == value)
        {
            return false;
        }

        theme.Tokens[token] = value;
        return true;
    }

    /// <summary>Renames a user theme. False for built-in or unknown themes and blank names.</summary>
    public static bool Rename(AppConfig config, string themeId, string name)
    {
        name = name?.Trim() ?? "";
        if (FindUser(config, themeId) is not { } theme || name.Length == 0 || theme.Name == name)
        {
            return false;
        }

        theme.Name = name;
        return true;
    }

    /// <summary>Deletes a user theme; layouts that used it fall back to the default theme.</summary>
    public static bool Delete(AppConfig config, string themeId)
    {
        if (FindUser(config, themeId) is not { } theme)
        {
            return false;
        }

        config.Themes.Remove(theme);
        foreach (var layout in config.Layouts.Where(l => string.Equals(l.ThemeId, theme.Id, StringComparison.OrdinalIgnoreCase)))
        {
            layout.ThemeId = Theme.DefaultId;
        }

        return true;
    }

    /// <summary>Points a layout at a theme (built-in or user). False when either does not exist or nothing changes.</summary>
    public static bool Assign(AppConfig config, string layoutId, string themeId)
    {
        var layout = LayoutSchemes.Find(config, layoutId);
        var theme = ThemeCatalog.All(config.Themes)
            .FirstOrDefault(t => string.Equals(t.Id, themeId, StringComparison.OrdinalIgnoreCase));
        if (layout is null || theme is null || layout.ThemeId == theme.Id)
        {
            return false;
        }

        layout.ThemeId = theme.Id;
        return true;
    }

    /// <summary>The user theme with the id; built-in themes are never returned.</summary>
    public static Theme? FindUser(AppConfig config, string themeId)
        => ThemeCatalog.IsBuiltIn(themeId)
            ? null
            : config.Themes.FirstOrDefault(t => string.Equals(t.Id, themeId, StringComparison.OrdinalIgnoreCase));

    public static bool SameTokens(Theme a, Theme b)
        => a.Tokens.Count == b.Tokens.Count
            && a.Tokens.All(kv => b.Tokens.TryGetValue(kv.Key, out var other) && other == kv.Value);

    public static string UniqueId(AppConfig config)
    {
        var taken = ThemeCatalog.All(config.Themes).Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        taken.UnionWith(config.Themes.Select(t => t.Id));
        for (var i = 1; ; i++)
        {
            var id = $"theme-{i}";
            if (!taken.Contains(id))
            {
                return id;
            }
        }
    }

    public static string UniqueName(AppConfig config, string name)
    {
        var taken = ThemeCatalog.All(config.Themes).Select(t => t.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!taken.Contains(name))
        {
            return name;
        }

        for (var i = 2; ; i++)
        {
            var candidate = $"{name} {i}";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
