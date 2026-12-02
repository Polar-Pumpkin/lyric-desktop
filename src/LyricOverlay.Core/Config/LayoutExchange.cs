using System.Text.Json;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.Core.Config;

/// <summary>Raised when a <c>.lyriclayout.json</c> file cannot be imported; the message is shown to the user.</summary>
public sealed class LayoutImportException : Exception
{
    public LayoutImportException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>
/// The <c>.lyriclayout.json</c> exchange format: one layout scheme plus a snapshot of the theme it
/// uses, so a layout looks the same on a machine that has never seen the author's custom theme.
/// </summary>
public static class LayoutExchange
{
    public const string FormatName = "lyriclayout";
    public const int FormatVersion = 1;
    public const string FileExtension = ".lyriclayout.json";

    /// <summary>Serializes a layout and its theme; null when the layout does not exist.</summary>
    public static string? Export(AppConfig config, string layoutId)
    {
        var layout = LayoutSchemes.Find(config, layoutId);
        if (layout is null)
        {
            return null;
        }

        var file = new LayoutFile
        {
            Format = FormatName,
            Version = FormatVersion,
            Layout = layout,
            Theme = ThemeCatalog.Find(layout.ThemeId, config.Themes),
        };
        return JsonSerializer.Serialize(file, ConfigSerializer.Options);
    }

    /// <summary>
    /// Adds the exported layout to <paramref name="config"/> under a new id (and a unique name), together
    /// with its theme when the config does not have an identical one. Nothing is changed on failure.
    /// </summary>
    /// <exception cref="LayoutImportException">The text is not a valid layout file.</exception>
    public static LayoutScheme Import(AppConfig config, string json)
    {
        LayoutFile? file;
        try
        {
            file = JsonSerializer.Deserialize<LayoutFile>(json, ConfigSerializer.Options);
        }
        catch (JsonException ex)
        {
            throw new LayoutImportException("不是有效的布局文件（JSON 格式错误）", ex);
        }

        if (file is null || !string.Equals(file.Format, FormatName, StringComparison.OrdinalIgnoreCase))
        {
            throw new LayoutImportException("不是 LyricOverlay 布局文件");
        }

        if (file.Version > FormatVersion)
        {
            throw new LayoutImportException("该布局文件由更新版本的 LyricOverlay 导出，请先升级软件");
        }

        if (file.Layout is null)
        {
            throw new LayoutImportException("布局文件里没有布局数据");
        }

        var layout = file.Layout;
        ConfigNormalizer.NormalizeLayout(layout);
        layout.Id = LayoutSchemes.UniqueId(config);
        layout.Name = LayoutSchemes.UniqueName(config, layout.Name);
        layout.ThemeId = ImportTheme(config, file.Theme, layout.ThemeId);
        config.Layouts.Add(layout);
        return layout;
    }

    /// <summary>The id of the theme the imported layout should use, adding a user theme when needed.</summary>
    private static string ImportTheme(AppConfig config, Theme? incoming, string referencedId)
    {
        if (incoming is null || string.IsNullOrWhiteSpace(incoming.Id))
        {
            // No snapshot: keep the reference only if it points at something we have.
            return ThemeCatalog.All(config.Themes).Any(t => string.Equals(t.Id, referencedId, StringComparison.OrdinalIgnoreCase))
                ? referencedId
                : Theme.DefaultId;
        }

        if (ThemeCatalog.IsBuiltIn(incoming.Id))
        {
            return ThemeCatalog.Find(incoming.Id, null).Id;
        }

        incoming.Name = string.IsNullOrWhiteSpace(incoming.Name) ? incoming.Id : incoming.Name;
        incoming.Tokens = new(
            (incoming.Tokens ?? new()).Where(kv => kv.Value is not null),
            StringComparer.OrdinalIgnoreCase);

        var same = config.Themes.FirstOrDefault(t => ThemeEditing.SameTokens(t, incoming));
        if (same is not null)
        {
            return same.Id;
        }

        if (config.Themes.Any(t => string.Equals(t.Id, incoming.Id, StringComparison.OrdinalIgnoreCase)))
        {
            incoming.Id = ThemeEditing.UniqueId(config);
        }

        config.Themes.Add(incoming);
        return incoming.Id;
    }

    private sealed class LayoutFile
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public LayoutScheme? Layout { get; set; }
        public Theme? Theme { get; set; }
    }
}
