using System.Text.Json;
using System.Text.Json.Serialization;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Loads and saves the application configuration as JSON. Missing or corrupt files
/// fall back to defaults; unknown or missing fields are tolerated.
/// </summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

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
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? AppConfig.CreateDefault();
            Normalize(config);
            return config;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppConfig.CreateDefault();
        }
    }

    private static void Normalize(AppConfig config)
    {
        config.Elements ??= new List<ElementConfig>();
        foreach (var element in config.Elements)
        {
            element.FontFamily ??= ElementConfig.DefaultFontFamily;
            element.FontColor ??= ElementConfig.DefaultFontColor;
            element.Alignment ??= ElementConfig.DefaultAlignment;
            element.KaraokeColor ??= ElementConfig.DefaultKaraokeColor;
            element.KaraokeRemainingColor ??= ElementConfig.DefaultKaraokeRemainingColor;
        }

        config.TargetDisplayDeviceName ??= "";
    }

    public void Save(AppConfig config)
    {
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(config, JsonOptions);
        var tempPath = _path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _path, overwrite: true);
    }
}
