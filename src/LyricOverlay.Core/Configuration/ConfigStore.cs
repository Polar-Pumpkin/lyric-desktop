using System.Text.Json;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Loads and saves the application configuration as JSON. Missing or corrupt files
/// fall back to defaults; unknown or missing fields are tolerated.
/// </summary>
public sealed class ConfigStore
{
    private readonly string _path;

    public ConfigStore(string path) => _path = path;

    public string Path => _path;

    public AppConfig Load()
    {
        if (!File.Exists(_path))
        {
            return AppConfig.CreateDefault();
        }

        try
        {
            var json = File.ReadAllText(_path);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonDefaults.Options) ?? AppConfig.CreateDefault();
            Normalize(config);
            return config;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppConfig.CreateDefault();
        }
    }

    /// <summary>
    /// Fills in defaults for fields a file (or an imported layout) may omit; also fixes up
    /// legacy progress configs. Public so the layout import path normalizes identically.
    /// </summary>
    public static void Normalize(AppConfig config)
    {
        config.Elements ??= new List<ElementConfig>();
        foreach (var element in config.Elements)
        {
            if (element is TextElementConfig text)
            {
                text.FontFamily ??= TextElementConfig.DefaultFontFamily;
                text.FontColor ??= TextElementConfig.DefaultFontColor;
            }

            if (element is KaraokeLineConfig karaoke)
            {
                karaoke.KaraokeColor ??= KaraokeLineConfig.DefaultKaraokeColor;
                karaoke.KaraokeRemainingColor ??= KaraokeLineConfig.DefaultKaraokeRemainingColor;
            }

            if (element is ProgressConfig progress
                && progress.Style == RatioDisplayStyle.Bar
                && !progress.ShowProgressBar)
            {
                progress.Style = RatioDisplayStyle.None;
                progress.ShowProgressBar = true;
            }
        }

        config.TargetDisplayDeviceName ??= "";
    }

    public void Save(AppConfig config)
    {
        var json = JsonSerializer.Serialize(config, JsonDefaults.Options);
        AtomicFileWriter.Write(_path, json);
    }
}
